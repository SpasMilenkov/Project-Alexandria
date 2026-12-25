import { useIntervalFn, useNow } from "@vueuse/core";
import { type Ref, computed, ref } from "vue";

const YEARS_BACK = 4;

/** Year and month stepping for a calendar, from four years ago up to the current month. */
export const useCalendarNav = (year: Ref<number>) => {
  // A page left open across midnight or New Year must still be able to reach "today".
  const now = useNow({ scheduler: (cb) => useIntervalFn(cb, 60_000) });
  const currentYear = computed(() => now.value.getFullYear());
  const currentMonth = computed(() => now.value.getMonth());
  const minYear = computed(() => currentYear.value - YEARS_BACK);

  const month = ref(currentMonth.value);

  const canGoBack = computed(() => year.value > minYear.value);
  const canGoForward = computed(() => year.value < currentYear.value);
  const canGoBackMonth = computed(() => month.value > 0 || canGoBack.value);
  const canGoForwardMonth = computed(() => canGoForward.value || month.value < currentMonth.value);

  // Stepping by year opens on "now" in the current year, otherwise on January.
  const goToYear = (target: number) => {
    year.value = target;
    month.value = target === currentYear.value ? currentMonth.value : 0;
  };

  const prevYear = () => {
    if (canGoBack.value) goToYear(year.value - 1);
  };

  const nextYear = () => {
    if (canGoForward.value) goToYear(year.value + 1);
  };

  const prevMonth = () => {
    if (!canGoBackMonth.value) return;

    if (month.value === 0) {
      year.value -= 1;
      month.value = 11;
      return;
    }

    month.value -= 1;
  };

  const nextMonth = () => {
    if (!canGoForwardMonth.value) return;

    if (month.value === 11) {
      year.value += 1;
      month.value = 0;
      return;
    }

    month.value += 1;
  };

  return {
    canGoBack,
    canGoBackMonth,
    canGoForward,
    canGoForwardMonth,
    month,
    nextMonth,
    nextYear,
    prevMonth,
    prevYear,
  };
};
