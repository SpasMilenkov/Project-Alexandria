import type { AuditLogResult } from "@/api/activity";
import type {
  DailyServiceStatus,
  PublicServiceCurrent,
  PublicServiceState,
} from "@/api/publicStatus";

import { getAuditMessage } from "@/composables/useAuditMessage";
import { AuditEventCode, OperationType, ServiceType } from "@/enums";
import { HomeActivityStyle, HomeStatusStyle } from "@/enums/home-widget";
import { auditEntityName } from "@/features/audit/links";
import { PUBLIC_SERVICE_LABELS } from "@/features/monitoring/public-status";
import {
  calendarDaysBetween,
  formatClockTime,
  formatDayMonth,
  formatDaysAgo,
  formatTimeAgo,
  localDayKey,
  utcDayKey,
} from "@/utils/date-formatters";

export const HOME_STATUS_STYLES = [
  {
    value: HomeStatusStyle.Beacon,
    label: "Beacon",
    description: "One verdict, with services when space allows.",
  },
  {
    value: HomeStatusStyle.Services,
    label: "Services",
    description: "A compact list of service states.",
  },
  {
    value: HomeStatusStyle.History,
    label: "History strip",
    description: "Thirty days of recorded incidents per service.",
  },
] as const;

export const HOME_ACTIVITY_STYLES = [
  {
    value: HomeActivityStyle.Feed,
    label: "Feed",
    description: "Recent events, with their time and action type.",
  },
  {
    value: HomeActivityStyle.ByDay,
    label: "By day",
    description: "The same recent events grouped by day.",
  },
] as const;

export type HomeServiceState = PublicServiceState | "Unknown";

export const HOME_STATUS_PRESENTATION = {
  Healthy: {
    label: "Operational",
    verdict: "No active incidents",
    icon: "i-lucide-circle-check",
    color: "success",
    text: "text-emerald-700 dark:text-emerald-400",
    fill: "bg-emerald-500",
    wash: "bg-emerald-500/10",
  },
  Degraded: {
    label: "Degraded",
    verdict: "Some services degraded",
    icon: "i-lucide-triangle-alert",
    color: "warning",
    text: "text-amber-700 dark:text-amber-400",
    fill: "bg-amber-500",
    wash: "bg-amber-500/10",
  },
  Down: {
    label: "Down",
    verdict: "Service disruption",
    icon: "i-lucide-alert-circle",
    color: "error",
    text: "text-red-700 dark:text-red-400",
    fill: "bg-red-500",
    wash: "bg-red-500/10",
  },
  Unknown: {
    label: "Unknown",
    verdict: "Status unknown",
    icon: "i-lucide-circle",
    color: "neutral",
    text: "text-gray-600 dark:text-gray-400",
    fill: "bg-gray-400 dark:bg-gray-600",
    wash: "bg-gray-500/10",
  },
} as const;

const SERVICES = [
  ServiceType.Api,
  ServiceType.MediaPreviews,
  ServiceType.DocumentPreviews,
  ServiceType.Transpilation,
  ServiceType.Lyrics,
  ServiceType.MediaMetadata,
  ServiceType.Playlist,
];

const serviceState = (value: unknown): HomeServiceState => {
  if (value === "Healthy" || value === "Degraded" || value === "Down") return value;

  return "Unknown";
};

export const homeCurrentStatusRows = (current: PublicServiceCurrent[]) =>
  SERVICES.map((service) => ({
    service,
    label: PUBLIC_SERVICE_LABELS[service],
    state: serviceState(current.find((item) => item.serviceType === service)?.status),
  }));

export const homeOverallStatus = (states: HomeServiceState[]): HomeServiceState => {
  if (states.includes("Down")) return "Down";
  if (states.includes("Degraded")) return "Degraded";
  if (!states.length || states.includes("Unknown")) return "Unknown";

  return "Healthy";
};

export const homeHistoryRows = (history: DailyServiceStatus[], now = new Date()) => {
  const today = Date.UTC(now.getUTCFullYear(), now.getUTCMonth(), now.getUTCDate());
  const dates = Array.from({ length: 30 }, (_, index) =>
    utcDayKey(today - (29 - index) * 86_400_000),
  );

  return SERVICES.map((service) => {
    const recorded = history.find((item) => item.serviceType === service)?.days ?? [];

    return {
      service,
      label: PUBLIC_SERVICE_LABELS[service],
      days: dates.map((date) => ({
        date,
        state: serviceState(recorded.find((day) => day.date === date)?.status),
      })),
    };
  });
};

const TROUBLE_ORDER: HomeServiceState[] = ["Down", "Degraded", "Unknown", "Healthy"];

/** Small cards cut the list short, so whatever needs attention comes first. */
export const homeTroubleFirst = <Row>(rows: Row[], stateOf: (row: Row) => HomeServiceState) =>
  [...rows].sort((a, b) => TROUBLE_ORDER.indexOf(stateOf(a)) - TROUBLE_ORDER.indexOf(stateOf(b)));

export const HOME_STATUS_COLUMN_GAP = 24;

/** The fewest columns that show every service, or as many services as the space allows. */
export const homeStatusGrid = (
  space: { width: number; height: number },
  { count, minWidth, minHeight }: { count: number; minWidth: number; minHeight: number },
) => {
  const fitting = Math.floor(space.height / minHeight);
  if (fitting < 1 || !count) return { columns: 1, rows: 0, columnWidth: space.width };

  const widest = Math.floor(
    (space.width + HOME_STATUS_COLUMN_GAP) / (minWidth + HOME_STATUS_COLUMN_GAP),
  );
  const columns = Math.min(Math.max(1, widest), Math.ceil(count / fitting));

  return {
    columns,
    rows: Math.min(fitting, Math.ceil(count / columns)),
    columnWidth: (space.width - HOME_STATUS_COLUMN_GAP * (columns - 1)) / columns,
  };
};

// Account events stay unnamed: their names are usernames and email addresses.
const NAMED_EVENTS = new Set([
  AuditEventCode.FileCreated,
  AuditEventCode.FileRenamed,
  AuditEventCode.FileMoved,
  AuditEventCode.FileSoftDeleted,
  AuditEventCode.FileRestored,
  AuditEventCode.FileDeletedPermanently,
  AuditEventCode.FileVersionCreated,
  AuditEventCode.FileVersionSoftDeleted,
  AuditEventCode.FileVersionRestored,
  AuditEventCode.FileVersionDeletedPermanently,
  AuditEventCode.FileActiveVersionChanged,
  AuditEventCode.FileDownloaded,
  AuditEventCode.FileVersionDownloaded,
  AuditEventCode.DirectoryCreated,
  AuditEventCode.DirectoryRenamed,
  AuditEventCode.DirectoryMoved,
  AuditEventCode.DirectorySoftDeleted,
  AuditEventCode.DirectoryRestored,
  AuditEventCode.DirectoryDeletedPermanently,
  AuditEventCode.TagCreated,
  AuditEventCode.TagRenamed,
  AuditEventCode.TagUpdated,
  AuditEventCode.TagSoftDeleted,
  AuditEventCode.TagRestored,
  AuditEventCode.TagDeletedPermanently,
  AuditEventCode.FileTagApplied,
  AuditEventCode.FileTagRemoved,
  AuditEventCode.ShareLinkCreated,
  AuditEventCode.ShareLinkRevoked,
  AuditEventCode.ShareLinkAccessed,
  AuditEventCode.PlaylistCreated,
  AuditEventCode.PlaylistRenamed,
  AuditEventCode.PlaylistSoftDeleted,
  AuditEventCode.PlaylistRestored,
  AuditEventCode.PlaylistDeletedPermanently,
  AuditEventCode.PlaylistItemsChanged,
  AuditEventCode.TrackCoverSet,
  AuditEventCode.TrackCoverRemoved,
  AuditEventCode.MediaMetadataEdited,
  AuditEventCode.LyricsUploaded,
  AuditEventCode.LyricsDeleted,
]);

export const homeActivityDescription = (event: AuditLogResult): string => {
  const label = getAuditMessage(event.eventCode);
  if (!NAMED_EVENTS.has(event.eventCode)) return label;

  const name = auditEntityName(event);
  if (!name) return label;

  return `${label} · ${name}`;
};

export const HOME_ACTIVITY_PRESENTATION = {
  [OperationType.Read]: {
    label: "Read",
    icon: "i-lucide-eye",
    color: "neutral",
    text: "text-gray-600 dark:text-gray-400",
  },
  [OperationType.Create]: {
    label: "Create",
    icon: "i-lucide-file-plus",
    color: "success",
    text: "text-emerald-700 dark:text-emerald-400",
  },
  [OperationType.Update]: {
    label: "Update",
    icon: "i-lucide-pencil",
    color: "warning",
    text: "text-amber-700 dark:text-amber-400",
  },
  [OperationType.Delete]: {
    label: "Delete",
    icon: "i-lucide-trash-2",
    color: "error",
    text: "text-red-700 dark:text-red-400",
  },
  [OperationType.Login]: {
    label: "Sign-in",
    icon: "i-lucide-log-in",
    color: "info",
    text: "text-blue-700 dark:text-blue-400",
  },
  [OperationType.Logout]: {
    label: "Sign-out",
    icon: "i-lucide-log-out",
    color: "neutral",
    text: "text-gray-600 dark:text-gray-400",
  },
} as const;

export const homeActivityPresentation = (operation: OperationType) =>
  HOME_ACTIVITY_PRESENTATION[operation] ?? HOME_ACTIVITY_PRESENTATION[OperationType.Read];

export interface HomeActivityGroup {
  label: string;
  events: AuditLogResult[];
}

export const homeActivityGroups = (
  events: AuditLogResult[],
  now = new Date(),
): HomeActivityGroup[] => {
  const groups: HomeActivityGroup[] = [
    { label: formatDaysAgo(0, { capitalize: true }), events: [] },
    { label: formatDaysAgo(1, { capitalize: true }), events: [] },
    { label: "Earlier", events: [] },
  ];

  for (const event of events) {
    const days = calendarDaysBetween(event.timestamp, now);
    let group = groups[2]!;
    if (days === 0) group = groups[0]!;
    else if (days === 1) group = groups[1]!;

    group.events.push(event);
  }

  return groups.filter((group) => group.events.length > 0);
};

export type HomeActivityDisplayRow =
  | { kind: "heading"; label: string; key: string }
  | { kind: "event"; event: AuditLogResult; key: string };

export const homeActivityDisplayRows = (
  groups: HomeActivityGroup[],
  height: number,
): HomeActivityDisplayRow[] => {
  const rows: HomeActivityDisplayRow[] = [];
  let remaining = height;

  for (const group of groups) {
    if (remaining < 64) break;

    rows.push({ kind: "heading", label: group.label, key: group.label });
    remaining -= 24;

    for (const [index, event] of group.events.entries()) {
      if (remaining < 40) return rows;

      rows.push({ kind: "event", event, key: `${group.label}-${index}` });
      remaining -= 40;
    }
  }

  return rows;
};

export const homeActivityTime = (timestamp: string, now = new Date()): string => {
  const date = new Date(timestamp);
  if (!Number.isFinite(date.getTime())) return "Date unavailable";

  const elapsed = Math.max(0, now.getTime() - date.getTime());
  if (elapsed < 3_600_000) return formatTimeAgo(date, { now: now.getTime(), style: "narrow" });
  if (localDayKey(date) === localDayKey(now)) return formatClockTime(date);

  return formatDayMonth(date);
};
