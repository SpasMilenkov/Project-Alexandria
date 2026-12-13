import { mount } from "@vue/test-utils";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { ref } from "vue";

import type { BackupStatus } from "@/api/backups";

import BackupStatusCard from "@/components/dashboard/admin/BackupStatusCard.vue";
import { BackupHealth, BackupRunOutcome } from "@/enums";

const mockUseQuery = vi.fn();
vi.mock("@pinia/colada", () => ({
  defineQueryOptions: (fn: unknown) => fn,
  useQuery: (...args: unknown[]) => mockUseQuery(...args),
}));
vi.mock("@/composables/useLiveRefresh", () => ({ useLiveRefresh: vi.fn() }));

const status = (overrides: Partial<BackupStatus> = {}): BackupStatus => ({
  archiving: true,
  archivingFailedAt: null,
  changesDroppedAt: null,
  health: BackupHealth.Healthy,
  lastArchivedAt: new Date().toISOString(),
  lastGoodBackupAt: new Date().toISOString(),
  lastRunAt: new Date().toISOString(),
  lastRunOutcome: BackupRunOutcome.Succeeded,
  lastTestRestoreAt: null,
  localEncrypted: false,
  nextBackupAt: new Date(Date.now() + 3_600_000).toISOString(),
  reportConfigured: true,
  reportedAt: new Date().toISOString(),
  s3Copy: false,
  scheduledTime: "03:00",
  testRestoreFailedAt: null,
  ...overrides,
});

const mountCard = (
  data: BackupStatus | undefined,
  isPending = false,
  error: Error | null = null,
) => {
  mockUseQuery.mockReturnValue({
    data: ref(data),
    error: ref(error),
    isPending: ref(isPending),
    refetch: vi.fn(),
  });

  return mount(BackupStatusCard);
};

describe("BackupStatusCard", () => {
  beforeEach(() => {
    mockUseQuery.mockReset();
  });

  it("leads with the state and lists the details", () => {
    const wrapper = mountCard(status());

    expect(wrapper.find("[data-backup-badge]").text()).toBe("Healthy");
    expect(wrapper.find("[data-backup-title]").text()).toBe("Backups are up to date");
    expect(wrapper.findAll("[data-backup-detail]")).toHaveLength(5);
    expect(wrapper.find("[aria-label='About database backups']").exists()).toBe(true);
    expect(wrapper.find("[data-backup-description]").exists()).toBe(false);
  });

  it("keeps what to fix on the card when backups need attention", () => {
    const wrapper = mountCard(status({ health: BackupHealth.Overdue }));

    expect(wrapper.find("[data-backup-badge]").text()).toBe("Overdue");
    expect(wrapper.find("[data-backup-description]").exists()).toBe(true);
  });

  it("shows only how to turn backups on before they are set up", () => {
    const wrapper = mountCard(status({ health: BackupHealth.NotSetUp, reportedAt: null }));

    expect(wrapper.find("[data-backup-badge]").text()).toBe("Not set up");
    expect(wrapper.find("[data-backup-description]").text()).toContain("Set up regular backups");
    expect(wrapper.findAll("[data-backup-detail]")).toHaveLength(0);
  });

  it("shows a spinner while the first answer is pending", () => {
    const wrapper = mountCard(undefined, true);

    expect(wrapper.find("[data-backup-badge]").exists()).toBe(false);
    expect(wrapper.find("[aria-label='Loading backup status']").exists()).toBe(true);
  });

  it("says when the status could not be loaded", () => {
    const wrapper = mountCard(undefined, false, new Error("Network down"));

    expect(wrapper.text()).toContain("Couldn't load the backup status");
    expect(wrapper.find("[data-backup-detail]").exists()).toBe(false);
  });
});
