import { PiniaColada } from "@pinia/colada";
import { flushPromises, mount } from "@vue/test-utils";
import { createPinia, setActivePinia } from "pinia";
import { afterEach, describe, expect, it, vi } from "vitest";

import { activityApi } from "@/api/activity";
import { monitoringApi } from "@/api/monitoring";
import ErrorCalendar from "@/components/dashboard/admin/monitoring/ErrorCalendar.vue";
import ActivityCalendar from "@/components/dashboard/audit/ActivityCalendar.vue";
import { OperationalEventSeverity, ServiceType } from "@/enums";
import { utcDayRange } from "@/features/audit/query";
import { useAuthStore } from "@/stores/auth";

const year = new Date().getFullYear();

const mountCalendar = async (view: typeof ActivityCalendar | typeof ErrorCalendar) => {
  const pinia = createPinia();
  setActivePinia(pinia);
  useAuthStore().user = { user: { id: "u1" } } as never;

  const wrapper = mount(view as typeof ActivityCalendar, {
    global: {
      plugins: [pinia, PiniaColada],
      stubs: {
        UAlert: true,
        UBadge: { template: "<span><slot /></span>" },
        UButton: { template: "<button><slot /></button>" },
        UIcon: true,
        teleport: true,
      },
    },
  });
  await flushPromises();
  return wrapper;
};

describe("year calendars", () => {
  afterEach(() => {
    vi.restoreAllMocks();
  });

  it("filters the activity page by the picked day", async () => {
    vi.spyOn(activityApi, "getActivitySummary").mockResolvedValue({
      activityPerDay: {
        [`${year}-01-05`]: { countPerOperation: { Create: 2, Read: 1 }, totalOperations: 3 },
      },
      totalActivity: 3,
    } as never);
    const wrapper = await mountCalendar(ActivityCalendar);

    await wrapper.get(".calendar-cell.interactive").trigger("click");

    expect(wrapper.text()).toContain("Create: 2");
    expect(wrapper.text()).toContain("Read: 1");
    expect(wrapper.emitted("select-day")).toEqual([[utcDayRange(year, 0, 5)]]);
    wrapper.unmount();
  });

  it("colours a day with a failure red and opens its events", async () => {
    const day = (key: string, severity: OperationalEventSeverity) => ({
      count: 2,
      day: key,
      serviceType: ServiceType.Api,
      severity,
    });
    vi.spyOn(monitoringApi, "getErrorCalendar").mockResolvedValue([
      day(`${year}-01-05`, OperationalEventSeverity.Failure),
      day(`${year}-01-06`, OperationalEventSeverity.DegradedPerformance),
    ] as never);
    const wrapper = await mountCalendar(ErrorCalendar);

    const [failed, degraded] = wrapper.findAll(".calendar-cell.interactive");
    expect(failed!.classes().join(" ")).toContain("bg-red-800");
    expect(degraded!.classes().join(" ")).toContain("bg-amber-800");

    await failed!.trigger("click");
    expect(wrapper.text()).toContain("API");
    await wrapper
      .findAll("button")
      .find((button) => button.text() === "View events")!
      .trigger("click");
    expect(wrapper.emitted("viewDay")).toEqual([[new Date(year, 0, 5)]]);
    wrapper.unmount();
  });
});
