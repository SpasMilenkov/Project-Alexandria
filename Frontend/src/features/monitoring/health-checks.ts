import { ServiceType } from "@/enums";

export interface HealthCheckDisplay {
  label: string;
  icon: string;
  // The service whose incidents this check raises, mirroring OperationalEventHealthPublisher.
  service: ServiceType;
}

// Workers carry the name of the feature they serve, so a row reads the same as its dashboard.
export const HEALTH_CHECK_DISPLAY: Record<string, HealthCheckDisplay> = {
  outbox: { icon: "i-lucide-send", label: "Message relay", service: ServiceType.Api },
  postgres: { icon: "i-lucide-database", label: "Database", service: ServiceType.Api },
  rabbitmq: { icon: "i-lucide-arrow-left-right", label: "Message queue", service: ServiceType.Api },
  storage: { icon: "i-lucide-hard-drive", label: "File storage", service: ServiceType.Api },
  "worker-documentworker": {
    icon: "i-lucide-file-text",
    label: "Document previews",
    service: ServiceType.DocumentPreviews,
  },
  "worker-lyricsworker": {
    icon: "i-lucide-scroll-text",
    label: "Lyrics",
    service: ServiceType.Lyrics,
  },
  "worker-mediametadataworker": {
    icon: "i-lucide-audio-lines",
    label: "Audio analysis",
    service: ServiceType.MediaMetadata,
  },
  "worker-mediaworker": {
    icon: "i-lucide-images",
    label: "Media previews",
    service: ServiceType.MediaPreviews,
  },
  "worker-playlistworker": {
    icon: "i-lucide-list-music",
    label: "Playlists",
    service: ServiceType.Playlist,
  },
  "worker-transpilationworker": {
    // Lucide has no file-conversion glyph.
    icon: "i-mdi-file-swap-outline",
    label: "Transpilation",
    service: ServiceType.Transpilation,
  },
};

// A check the server adds later still gets a readable name until it is listed above.
export const fallbackCheckLabel = (name: string): string => {
  const words = name
    .replace(/^worker-/u, "")
    .replace(/(?<lower>[a-z])(?<upper>[A-Z])/gu, "$<lower> $<upper>")
    .replace(/[_-]/gu, " ")
    .toLowerCase();

  return words.charAt(0).toUpperCase() + words.slice(1);
};

export const checkLabel = (name: string): string =>
  HEALTH_CHECK_DISPLAY[name]?.label ?? fallbackCheckLabel(name);

export const checkIcon = (name: string): string =>
  HEALTH_CHECK_DISPLAY[name]?.icon ?? "i-lucide-circle-question-mark";

export const checkService = (name: string): ServiceType | undefined =>
  HEALTH_CHECK_DISPLAY[name]?.service;
