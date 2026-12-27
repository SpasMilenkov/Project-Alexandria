import type { VariantTrack } from "@/stores/player/transport";

export const SPEED_OPTIONS = [0.5, 0.75, 1, 1.25, 1.5, 2];

// A portrait 1080p lane is 1080 wide and 1920 tall; qualities are named by the short side.
export const shortSide = (track: VariantTrack): number => {
  if (track.width === null || track.height === null) return track.height ?? 0;
  return Math.min(track.width, track.height);
};

/** "1080p", or null when the stream does not say how large its picture is. */
export const sizeLabel = (track: VariantTrack): string | null => {
  const size = shortSide(track);
  if (size === 0) return null;
  return `${size}p`;
};

export const formatBitrate = (bps: number): string => {
  if (bps >= 1_000_000) return `${(bps / 1_000_000).toFixed(1)} Mbps`;
  return `${Math.round(bps / 1_000)} kbps`;
};

// Several audio lanes can share one picture size; the richest one stands for the size.
export const videoQualityOptions = (tracks: VariantTrack[]): VariantTrack[] => {
  const bySize = new Map<number, VariantTrack>();

  for (const track of tracks) {
    const size = shortSide(track);
    const existing = bySize.get(size);
    if (!existing || track.bandwidth > existing.bandwidth) bySize.set(size, track);
  }

  return Array.from(bySize.values()).sort((a, b) => shortSide(b) - shortSide(a));
};
