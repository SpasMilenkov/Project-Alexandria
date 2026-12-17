import { flushPromises, mount } from "@vue/test-utils";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { ref } from "vue";

import type { EnrichmentFailure, EnrichmentFailuresResponse } from "@/api/audioAnalysis";

import AnalysisFailuresPanel from "@/components/dashboard/integrations/AnalysisFailuresPanel.vue";
import { EnrichmentFailureReason, JobType } from "@/enums";
import { attemptLabel } from "@/features/monitoring/analysis-failures";

const mockUseQuery = vi.fn();
vi.mock("@pinia/colada", () => ({
  defineQueryOptions: (fn: unknown) => fn,
  useQuery: (...args: unknown[]) => mockUseQuery(...args),
}));

const requeueFailed = vi.fn();
const requeueJob = vi.fn();
vi.mock("@/mutations/jobs", () => ({
  useRequeueFailedJobs: () => ({ isLoading: ref(false), mutateAsync: requeueFailed }),
  useRequeueJob: () => ({ mutateAsync: requeueJob }),
}));

const toast = { error: vi.fn(), info: vi.fn(), success: vi.fn() };
vi.mock("@/composables/useAppToast", () => ({ useAppToast: () => toast }));
vi.mock("@/composables/useLiveRefresh", () => ({ useLiveRefresh: vi.fn() }));

const NOW = Date.UTC(2026, 11, 16, 14);

const failure = (overrides: Partial<EnrichmentFailure> = {}): EnrichmentFailure => ({
  backbone: "Effnet",
  errorDetail: "batch timed out",
  failedAttempts: 4,
  fileId: "3f2a9c1e-0000-4000-8000-000000000001",
  jobId: "j1",
  lastAttemptAt: "2026-12-16T12:00:00Z",
  nextAttemptAt: "2026-12-17T12:00:00Z",
  reason: EnrichmentFailureReason.TimedOut,
  ...overrides,
});

const response = (items: EnrichmentFailure[]): EnrichmentFailuresResponse => ({
  failures: {
    currentPage: 1,
    hasNext: false,
    hasPrevious: false,
    items,
    pageSize: 10,
    totalCount: items.length,
    totalPages: 1,
  },
  maxAttempts: 5,
  needsRequeueCount: items.filter((item) => item.nextAttemptAt === null).length,
  reasons:
    items.length > 0 ? [{ count: items.length, reason: EnrichmentFailureReason.TimedOut }] : [],
});

const mountPanel = (data: EnrichmentFailuresResponse | undefined) => {
  mockUseQuery.mockReturnValue({
    data: ref(data),
    error: ref<Error | null>(null),
    isPending: ref(data === undefined),
    refetch: vi.fn(),
  });

  return mount(AnalysisFailuresPanel);
};

describe("AnalysisFailuresPanel", () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it("lists each file with its reason and attempts", () => {
    const wrapper = mountPanel(
      response([
        failure(),
        failure({
          failedAttempts: 5,
          fileId: "b7d40e52-0000-4000-8000-000000000002",
          jobId: "j2",
          nextAttemptAt: null,
        }),
      ]),
    );

    const rows = wrapper.findAll("[data-analysis-failure]");
    expect(rows[0]?.text()).toContain("3F2A9C1E");
    expect(rows[0]?.text()).toContain("The analysis didn't finish in time");
    expect(rows[1]?.text()).toContain("B7D40E52");
    expect(rows[1]?.text()).toContain("Gave up after 5 tries");

    const summary = wrapper.find("[data-failure-summary]").text();
    expect(summary).toContain("2 timed out");
    expect(summary).toContain("1 needs a requeue");
  });

  it("requeues one file through its newest job", async () => {
    const wrapper = mountPanel(response([failure()]));

    await wrapper.find("[data-analysis-failure] button").trigger("click");
    await flushPromises();

    expect(requeueJob).toHaveBeenCalledWith("j1");
    expect(toast.success).toHaveBeenCalledWith("Requeued file 3F2A9C1E");
  });

  it("requeues every failed file at once", async () => {
    requeueFailed.mockResolvedValue({ requeued: 139 });
    const wrapper = mountPanel(response([failure()]));

    const button = wrapper.findAll("button").find((b) => b.text().includes("Requeue all"));
    await button?.trigger("click");
    await flushPromises();

    expect(requeueFailed).toHaveBeenCalledWith({ limit: 500, type: JobType.MetadataEnrichment });
    expect(toast.success).toHaveBeenCalledWith("Requeued 139 files");
  });

  it("offers no requeue without failures", () => {
    const wrapper = mountPanel(response([]));

    expect(wrapper.text()).toContain("No failed files");
    expect(wrapper.text()).not.toContain("Requeue all");
  });
});

describe("attemptLabel", () => {
  it("says when the next try comes", () => {
    expect(attemptLabel(failure(), 5, NOW)).toBe("Try 4 of 5, retries in 22 hours");
  });

  it("does not promise a time that has passed", () => {
    const overdue = failure({ nextAttemptAt: "2026-12-16T13:55:00Z" });

    expect(attemptLabel(overdue, 5, NOW)).toBe("Try 4 of 5, retries soon");
  });

  it("separates files that ran out of tries from ones never retried", () => {
    expect(attemptLabel(failure({ failedAttempts: 5, nextAttemptAt: null }), 5, NOW)).toBe(
      "Gave up after 5 tries",
    );
    expect(attemptLabel(failure({ failedAttempts: 1, nextAttemptAt: null }), 5, NOW)).toBe(
      "1 try, won't retry on its own",
    );
  });
});
