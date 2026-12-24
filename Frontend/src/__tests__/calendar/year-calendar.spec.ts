import { mount } from "@vue/test-utils";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { effectScope, nextTick, ref } from "vue";

import CalendarHeatmap from "@/components/common/calendar/CalendarHeatmap.vue";
import { useCalendarNav } from "@/composables/useCalendarNav";
import { CALENDAR_RAMPS } from "@/features/calendar/heatmap";
import { buildYearGrid, isInMonth } from "@/features/calendar/year-grid";
import { localDayKey } from "@/utils/date-formatters";

const gridWith = (year: number, counts: Record<string, number>) =>
  buildYearGrid(year, (date) => {
    const count = counts[localDayKey(date)];
    return count === undefined ? undefined : { count, details: `made of ${count}` };
  });

describe("buildYearGrid", () => {
  it.each([
    [2024, 366],
    [2026, 365],
  ])("lays %i out in full Monday-first weeks", (year, dayCount) => {
    const { weeks } = gridWith(year, {});
    const days = weeks.flat().filter((day) => !day.isPadding);

    expect(days).toHaveLength(dayCount);
    expect(weeks.every((week) => week.length === 7)).toBe(true);
    expect(weeks.every((week) => (week[0]?.date?.getDay() ?? 1) === 1)).toBe(true);
  });

  it("blanks the other month's days in a shared week", () => {
    const { monthBlocks } = gridWith(2026, {});

    for (const block of monthBlocks) {
      const days = block.weeks.flat().filter((day) => !day.isPadding);
      expect(days.every((day) => isInMonth(day, block.month))).toBe(true);
      expect(days).toHaveLength(new Date(2026, block.month + 1, 0).getDate());
    }
  });

  it("scales intensity to the busiest day and sums the year", () => {
    const grid = gridWith(2026, { "2026-03-01": 1, "2026-03-02": 4 });
    const busy = grid.weeks.flat().filter((day) => day.count > 0);

    expect(busy.map((day) => day.intensity)).toEqual([1, 4]);
    expect(grid.total).toBe(5);
  });
});

describe("useCalendarNav", () => {
  beforeEach(() => {
    vi.useFakeTimers();
  });
  afterEach(() => {
    vi.useRealTimers();
  });

  const startAt = (now: Date) => {
    vi.setSystemTime(now);
    const year = ref(now.getFullYear());
    const scope = effectScope();
    const nav = scope.run(() => useCalendarNav(year))!;
    return { nav, scope, year };
  };

  it("steps back from January to December and forward again", async () => {
    const { nav, scope, year } = startAt(new Date(2026, 0, 15));

    nav.prevMonth();
    await nextTick();
    expect([year.value, nav.month.value]).toEqual([2025, 11]);

    nav.nextMonth();
    await nextTick();
    expect([year.value, nav.month.value]).toEqual([2026, 0]);
    expect(nav.canGoForwardMonth.value).toBe(false);
    scope.stop();
  });

  it("reaches the new year on a page left open", () => {
    const { nav, scope, year } = startAt(new Date(2026, 11, 31, 23, 59, 30));
    expect(nav.canGoForward.value).toBe(false);

    vi.advanceTimersByTime(60_000);
    nav.nextYear();

    expect([year.value, nav.month.value]).toEqual([2027, 0]);
    scope.stop();
  });
});

describe("CalendarHeatmap", () => {
  const mountHeatmap = (props: Record<string, unknown> = {}) => {
    const wrapper = mount(CalendarHeatmap, {
      global: {
        stubs: {
          UAlert: true,
          UBadge: { template: "<span><slot /></span>" },
          UButton: { template: "<button><slot /></button>" },
          UIcon: true,
          teleport: true,
        },
      },
      props: {
        error: null,
        filter: null,
        filters: [
          { label: "All", value: null },
          { label: "One", value: 1 },
        ],
        grid: gridWith(2026, { "2026-03-02": 4 }),
        hasData: true,
        labels: {
          error: "Failed",
          filter: "Filter",
          loading: "Loading",
          none: "items",
          unit: "item",
        },
        legend: [{ before: "Less", ramp: CALENDAR_RAMPS.sky }],
        "onUpdate:filter": (filter: unknown) => wrapper.setProps({ filter } as never),
        "onUpdate:selectedDay": (selectedDay: unknown) =>
          wrapper.setProps({ selectedDay } as never),
        rampFor: () => CALENDAR_RAMPS.sky,
        selectedDay: null,
        year: 2026,
        ...props,
      } as never,
      slots: { "day-details": ({ details }: { details: string }) => details },
    });
    return wrapper;
  };

  it("opens a day's details, closes them on a second click, and clears them on a filter", async () => {
    const wrapper = mountHeatmap();
    const cell = wrapper.get(".calendar-cell.interactive");

    await cell.trigger("click");
    expect(wrapper.text()).toContain("made of 4");
    await cell.trigger("click");
    expect(wrapper.text()).not.toContain("made of 4");

    await cell.trigger("click");
    await wrapper
      .findAll("button")
      .find((button) => button.text() === "One")!
      .trigger("click");
    await nextTick();
    expect(wrapper.text()).not.toContain("made of 4");
    wrapper.unmount();
  });

  it("names the hovered day without rendering the cells again", async () => {
    const rampFor = vi.fn(() => CALENDAR_RAMPS.sky);
    const wrapper = mountHeatmap({ rampFor });
    const cell = wrapper.get(".calendar-cell.interactive");
    rampFor.mockClear();

    await cell.trigger("mouseenter");
    await cell.trigger("mousemove");

    expect(wrapper.text()).toContain("4 items · ");
    expect(rampFor).not.toHaveBeenCalled();
    wrapper.unmount();
  });

  it("tells a year still loading from an empty one", () => {
    const loading = mountHeatmap({ grid: gridWith(2026, {}), hasData: false });
    const empty = mountHeatmap({ grid: gridWith(2026, {}) });

    expect(loading.text()).not.toContain("No items recorded");
    expect(empty.text()).toContain("No items recorded for 2026");
    loading.unmount();
    empty.unmount();
  });
});
