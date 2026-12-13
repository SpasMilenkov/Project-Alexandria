import {
  OperationalEventCode,
  OperationalEventSeverity,
  OperationalEventStatus,
  ServiceType,
} from "@/enums";

export const SERVICE_LABELS: Record<ServiceType, string> = {
  [ServiceType.Api]: "API",
  [ServiceType.DocumentPreviews]: "Document previews",
  [ServiceType.Lyrics]: "Lyrics",
  [ServiceType.MediaMetadata]: "Audio analysis",
  [ServiceType.MediaPreviews]: "Media previews",
  [ServiceType.Playlist]: "Playlists",
  [ServiceType.Transpilation]: "Transpilation",
};

export const SERVICE_ICONS: Record<ServiceType, string> = {
  [ServiceType.Api]: "i-lucide-server",
  [ServiceType.DocumentPreviews]: "i-lucide-file-text",
  [ServiceType.Lyrics]: "i-lucide-scroll-text",
  [ServiceType.MediaMetadata]: "i-lucide-audio-lines",
  [ServiceType.MediaPreviews]: "i-lucide-images",
  [ServiceType.Playlist]: "i-lucide-list-music",
  // Lucide has no file-conversion glyph.
  [ServiceType.Transpilation]: "i-mdi-file-swap-outline",
};

// Single source for the surfaces that enumerate services; a new ServiceType
// must appear here to show up in incident history.
export const MONITORED_SERVICES: ServiceType[] = [
  ServiceType.Api,
  ServiceType.MediaPreviews,
  ServiceType.DocumentPreviews,
  ServiceType.Transpilation,
  ServiceType.Lyrics,
  ServiceType.MediaMetadata,
  ServiceType.Playlist,
];

export const EVENT_CODE_LABELS: Record<OperationalEventCode, string> = {
  [OperationalEventCode.ErrorRateThresholdExceeded]: "Error Rate Threshold Exceeded",
  [OperationalEventCode.HealthcheckUnhealthy]: "Healthcheck Unhealthy",
  [OperationalEventCode.HealthcheckUnreachable]: "Healthcheck Unreachable",
  [OperationalEventCode.UserReportedProblem]: "User Reported Problem",
  [OperationalEventCode.WorkerCycleFailure]: "Worker Cycle Failure",
};

export const EVENT_CODE_ICONS: Record<OperationalEventCode, string> = {
  [OperationalEventCode.ErrorRateThresholdExceeded]: "i-lucide-trending-up",
  [OperationalEventCode.HealthcheckUnhealthy]: "i-lucide-heart-off",
  [OperationalEventCode.HealthcheckUnreachable]: "i-lucide-unplug",
  [OperationalEventCode.UserReportedProblem]: "i-lucide-message-square-warning",
  [OperationalEventCode.WorkerCycleFailure]: "i-lucide-circle-alert",
};

export const SEVERITY_LABELS: Record<OperationalEventSeverity, string> = {
  [OperationalEventSeverity.DegradedPerformance]: "Degraded Performance",
  [OperationalEventSeverity.Failure]: "Failure",
  [OperationalEventSeverity.PartialFailure]: "Partial Failure",
};

type SeverityBadgeColor = "error" | "warning" | "info";

export const SEVERITY_BADGE_COLORS: Record<OperationalEventSeverity, SeverityBadgeColor> = {
  [OperationalEventSeverity.DegradedPerformance]: "info",
  [OperationalEventSeverity.Failure]: "error",
  [OperationalEventSeverity.PartialFailure]: "warning",
};

export const STATUS_LABELS: Record<OperationalEventStatus, string> = {
  [OperationalEventStatus.Active]: "Active",
  [OperationalEventStatus.Resolved]: "Resolved",
};

// Mirrors GetPublicStatusEndpoint: no active event = healthy, Failure = down.
export const serviceHealth = (
  activeEvent: { severity: OperationalEventSeverity } | undefined | null,
): { label: string; dot: string; text: string } => {
  if (!activeEvent)
    return {
      dot: "bg-emerald-500",
      label: "Healthy",
      text: "text-emerald-600 dark:text-emerald-400",
    };
  if (activeEvent.severity === OperationalEventSeverity.Failure)
    return { dot: "bg-red-500", label: "Down", text: "text-red-600 dark:text-red-400" };
  return { dot: "bg-amber-500", label: "Degraded", text: "text-amber-600 dark:text-amber-400" };
};
