// oxlint-disable max-statements max-lines-per-function
import { type Ref, computed, onBeforeUnmount, onUnmounted, ref, watch } from "vue";

import { attemptRefresh } from "@/api/client";
import { type MediaFileDto, streamingApi } from "@/api/streaming";
import { ListeningHistoryTracker } from "@/features/player/history-tracker";
import { isAudioFile } from "@/features/player/source";
import { RESUME_CUTOFF_FROM_END, RESUME_MIN_SECONDS } from "@/features/player/video-resume";
import { closeSession, startSession } from "@/mutations/streaming";
import { usePlayerStore } from "@/stores/stream-player";
import { logger } from "@/utils/logger";

const REFRESH_INTERVAL_MS = 10 * 30 * 1_000;

export interface PlayerEngineOptions {
  getThumbnailUrl?: () => string | null | undefined;
  mediaKind: "audio" | "video";
  // A file is only loaded once this says so.
  isWanted?: () => boolean;
  // Offer the saved spot instead of continuing from it. Asked as each file loads.
  asksToResume?: () => boolean;
  // Asked once per auto-resumed load; true starts the file from the beginning instead.
  consumeRestart?: (fileId: string) => boolean;
}

// A few seconds in counts as not started, the last few as finished.
const resumableSpot = (position: number, duration: number | null): number | null => {
  if (position <= RESUME_MIN_SECONDS) return null;

  const nearEnd =
    duration !== null && duration > 0 && position >= duration - RESUME_CUTOFF_FROM_END;
  if (nearEnd) return null;

  return position;
};

export const usePlayerEngine = (
  videoRef: Ref<HTMLVideoElement | null>,
  options: PlayerEngineOptions,
) => {
  const store = usePlayerStore();
  const { mutateAsync: endSessionAsync } = closeSession();
  const { mutateAsync: openSessionAsync } = startSession();

  const historyTracker = new ListeningHistoryTracker({
    startSession: (fileId, startPositionSeconds) =>
      openSessionAsync({ fileId, startPositionSeconds }),
    closeSession: (sessionId, payload) => endSessionAsync({ sessionId, req: payload }),
    verifyClosed: async (sessionId, fileId) => {
      const history = await streamingApi.getHistoryByFile(fileId).catch(() => null);
      if (!history) return false;
      const sessions = await streamingApi.getSessions(history.id).catch(() => null);
      return sessions?.items.some((s) => s.id === sessionId && s.endedAt !== null) ?? false;
    },
    currentFileId: () => store.nowPlaying?.file.fileId ?? null,
  });
  const disposeHistoryFlush = store.registerHistoryFlush(() => historyTracker.flush());

  // Every engine hears store changes, but only the one whose kind matches the
  // playing file may report back. Otherwise a paused audio element keeps
  // writing transport state, media session and ended events over the video.
  const isActiveEngine = () =>
    (store.nowPlaying === null || isAudioFile(store.nowPlaying.file)) ===
    (options.mediaKind === "audio");

  const playerReady = computed(() => store.engineReady);
  const isBuffering = computed(() => store.engineBuffering);
  const loadError = computed(() => store.engineLoadError);
  const resumePrompt = ref<{ positionSeconds: number } | null>(null);
  const autoResumedAt = ref<number | null>(null);
  // Loading or about to play, as opposed to paused.
  const isStarting = ref(false);

  let shakaPlayer: any = null;
  let shakaInitPromise: Promise<void> | null = null;
  let disposeEngine: (() => void) | null = null;
  let requestedInstanceId: number | null = null;
  let loadedInstanceId: number | null = null;
  let loadedFileId: string | null = null;
  let loadedVersionId: string | null = null;
  let currentManifestUrl = "";
  let ownsMediaSession = false;

  let pendingResumePosition: number | null = null;
  let pendingLoadSequence = 0;
  let pendingRestored = false;

  let loadSequenceCounter = 0;

  const delayedPlay = (element: HTMLVideoElement | null, sequence: number) => {
    if (!element) return;
    setTimeout(() => {
      if (sequence !== loadSequenceCounter) return;
      const attempt = element.play();
      if (attempt && typeof attempt.catch === "function") {
        attempt.catch((err: unknown) => {
          if ((err as { name?: string })?.name === "AbortError") return;
          if (sequence !== loadSequenceCounter) return;
          store.setEngineLoadError("Playback was blocked. Press play to retry.");
        });
      }
    }, 50);
  };

  const listenedSeconds = ref(0);
  let playbackSessionOpen = false;
  let listenTicker: ReturnType<typeof setInterval> | null = null;
  let refreshTicker: ReturnType<typeof setInterval> | null = null;

  const startRefreshTicker = () => {
    if (refreshTicker !== null) return;
    refreshTicker = setInterval(() => attemptRefresh(), REFRESH_INTERVAL_MS);
  };

  const stopRefreshTicker = () => {
    if (refreshTicker === null) return;
    clearInterval(refreshTicker);
    refreshTicker = null;
  };

  const startListenTicker = () => {
    if (listenTicker !== null) return;
    listenTicker = setInterval(() => {
      if (
        videoRef.value &&
        !videoRef.value.paused &&
        !videoRef.value.seeking &&
        !isBuffering.value
      ) {
        listenedSeconds.value++;
      }
    }, 1_000);
  };

  const stopListenTicker = () => {
    if (listenTicker === null) return;
    clearInterval(listenTicker);
    listenTicker = null;
  };

  const closeActiveSession = (playbackFinished = false) => {
    if (!playbackSessionOpen) return;

    playbackSessionOpen = false;
    if (!videoRef.value) return;
    stopListenTicker();
    historyTracker.closeActive({
      endPositionSeconds: Math.floor(videoRef.value.currentTime),
      listenedSeconds: listenedSeconds.value,
      playbackFinished: playbackFinished || videoRef.value.ended,
    });
    listenedSeconds.value = 0;
  };

  const openNewSession = () => {
    if (!store.nowPlaying || !videoRef.value) return;

    if (playbackSessionOpen) {
      startListenTicker();

      return;
    }

    closeActiveSession();
    listenedSeconds.value = 0;
    historyTracker.openNew(store.nowPlaying.file.fileId, Math.floor(videoRef.value.currentTime));
    playbackSessionOpen = true;
    startListenTicker();
  };

  const acceptResumePrompt = () => {
    if (resumePrompt.value && videoRef.value) {
      videoRef.value.currentTime = resumePrompt.value.positionSeconds;
    }
    resumePrompt.value = null;
    videoRef.value?.play();
  };

  const dismissResumePrompt = () => {
    resumePrompt.value = null;
    videoRef.value?.play();
  };

  const syncVariantTracks = () => {
    if (!shakaPlayer || !isActiveEngine()) return;
    const tracks = shakaPlayer.getVariantTracks();
    store.setVariantTracks(tracks);
    const active = tracks.find((t: any) => t.active);
    store.setActiveVariantId(store.abrEnabled ? null : (active?.id ?? null));
  };

  const syncPositionState = () => {
    if (!("mediaSession" in navigator) || !videoRef.value) return;
    const { duration, currentTime, playbackRate, paused } = videoRef.value;
    navigator.mediaSession.playbackState = paused ? "paused" : "playing";
    if (duration && isFinite(duration)) {
      navigator.mediaSession.setPositionState({ duration, position: currentTime, playbackRate });
    }
  };

  const updateMediaSession = (file: MediaFileDto | null) => {
    if (!("mediaSession" in navigator) || !file) return;
    const thumbnailUrl = options.getThumbnailUrl?.();
    ownsMediaSession = true;
    navigator.mediaSession.metadata = new MediaMetadata({
      title: file.title ?? file.fileName,
      artist: file.artist ?? undefined,
      album: file.album ?? undefined,
      artwork: thumbnailUrl ? [{ src: thumbnailUrl, sizes: "512x512", type: "image/jpeg" }] : [],
    });
    navigator.mediaSession.setActionHandler("play", () => videoRef.value?.play());
    navigator.mediaSession.setActionHandler("pause", () => videoRef.value?.pause());
    navigator.mediaSession.setActionHandler("previoustrack", () => {
      if (store.hasPrevious) store.previous();
    });
    navigator.mediaSession.setActionHandler("nexttrack", () => {
      if (store.hasNext) store.next();
    });
    navigator.mediaSession.setActionHandler("seekto", (details) => {
      if (videoRef.value && details.seekTime !== null && details.seekTime !== undefined) {
        videoRef.value.currentTime = details.seekTime;
        syncPositionState();
      }
    });
    navigator.mediaSession.setActionHandler("seekforward", (details) => {
      if (videoRef.value) {
        videoRef.value.currentTime += details.seekOffset ?? 10;
        syncPositionState();
      }
    });
    navigator.mediaSession.setActionHandler("seekbackward", (details) => {
      if (videoRef.value) {
        videoRef.value.currentTime -= details.seekOffset ?? 10;
        syncPositionState();
      }
    });
  };

  const clearMediaSession = () => {
    if (!("mediaSession" in navigator) || !ownsMediaSession) return;
    ownsMediaSession = false;
    navigator.mediaSession.metadata = null;
    navigator.mediaSession.playbackState = "none";
    (
      [
        "play",
        "pause",
        "previoustrack",
        "nexttrack",
        "seekto",
        "seekforward",
        "seekbackward",
      ] as const
    ).forEach((a) => navigator.mediaSession.setActionHandler(a, null));
  };

  const initShaka = () => {
    if (shakaInitPromise) return shakaInitPromise;

    shakaInitPromise = (async () => {
      try {
        const shaka = (await import("shaka-player/dist/shaka-player.compiled.js")) as any;
        shaka.polyfill?.installAll?.();

        if (!shaka.Player.isBrowserSupported()) {
          store.setEngineLoadError("Browser doesn't support adaptive streaming.");
          return;
        }

        if (shakaPlayer) {
          await shakaPlayer.destroy();
          shakaPlayer = null;
        }

        shakaPlayer = new shaka.Player();
        await shakaPlayer.attach(videoRef.value);

        videoRef.value?.addEventListener("loadedmetadata", () => {
          const el = videoRef.value;
          if (!el || !isActiveEngine()) return;

          const dur = el.duration;
          if (dur && isFinite(dur)) {
            store.setDuration(dur);
          }

          const pos = pendingResumePosition;
          pendingResumePosition = null;
          const wasRestored = pendingRestored;
          pendingRestored = false;

          if (wasRestored) {
            el.pause();
          } else if (
            pos !== null &&
            dur &&
            isFinite(dur) &&
            pos > RESUME_MIN_SECONDS &&
            pos < dur - RESUME_CUTOFF_FROM_END
          ) {
            isStarting.value = false;
            resumePrompt.value = { positionSeconds: pos };
            el.pause();
          } else {
            delayedPlay(el, pendingLoadSequence);
          }
        });

        videoRef.value?.addEventListener("playing", () => {
          if (!isActiveEngine()) {
            videoRef.value?.pause();
            return;
          }
          isStarting.value = false;
          store.setIsPlaying(true);
          openNewSession();
          syncPositionState();
        });

        videoRef.value?.addEventListener("pause", () => {
          closeActiveSession();
          if (!isActiveEngine()) return;
          store.setIsPlaying(false);
          syncPositionState();
        });

        videoRef.value?.addEventListener("seeking", stopListenTicker);

        videoRef.value?.addEventListener("seeked", () => {
          if (playbackSessionOpen && !videoRef.value?.paused && !isBuffering.value) {
            startListenTicker();
          }
        });

        videoRef.value?.addEventListener("timeupdate", () => {
          if (!isActiveEngine()) return;
          store.setCurrentTime(videoRef.value?.currentTime ?? 0);
          const dur = videoRef.value?.duration;
          if (dur && isFinite(dur)) store.setDuration(dur);
          syncPositionState();
        });

        videoRef.value?.addEventListener("ratechange", () => {
          if (!isActiveEngine()) return;
          store.setPlaybackRateState(videoRef.value?.playbackRate ?? 1);
        });

        videoRef.value?.addEventListener("ended", () => {
          closeActiveSession(true);
          resumePrompt.value = null;
          if (!isActiveEngine()) return;
          store.setIsPlaying(false);
          if (loadedInstanceId !== null) store.handleTrackEnded(loadedInstanceId);
        });

        shakaPlayer.addEventListener("buffering", (e: any) => {
          if (isActiveEngine()) store.setEngineBuffering(e.buffering);

          if (e.buffering) {
            stopListenTicker();
          } else if (playbackSessionOpen && !videoRef.value?.paused && !videoRef.value?.seeking) {
            startListenTicker();
          }
        });

        shakaPlayer.addEventListener("adaptation", syncVariantTracks);
        shakaPlayer.addEventListener("trackschanged", syncVariantTracks);

        shakaPlayer.addEventListener("error", async (e: any) => {
          const err = e.detail;
          const isAuthError = err?.code === 1001 && err?.data?.[1] === 401;
          if (isAuthError && videoRef.value && currentManifestUrl) {
            const resumeAt = videoRef.value.currentTime;
            const wasPaused = videoRef.value.paused;
            try {
              await attemptRefresh();
              await shakaPlayer.load(currentManifestUrl, resumeAt);
              if (!wasPaused) videoRef.value.play();
            } catch {
              store.setEngineLoadError("Session expired. Please refresh the page.");
            }
            return;
          }
          if (!isActiveEngine()) return;
          store.setEngineLoadError(err?.message ?? "Playback error.");
          store.setEngineBuffering(false);
        });

        store.setEngineReady(true);
        startRefreshTicker();

        if (videoRef.value) {
          videoRef.value.volume = store.volume;
          videoRef.value.addEventListener("volumechange", () => {
            store.setVolume(videoRef.value?.volume ?? 0.5);
          });
        }

        disposeEngine = store.registerEngine(options.mediaKind, {
          play: () => videoRef.value?.play(),
          pause: () => videoRef.value?.pause(),
          seek: (t) => {
            if (videoRef.value) videoRef.value.currentTime = t;
          },
          setVolume: (v) => {
            if (videoRef.value) videoRef.value.volume = v;
          },
          setPlaybackRate: (rate) => {
            if (videoRef.value) videoRef.value.playbackRate = rate;
          },
          selectVariant: (id) => {
            if (!shakaPlayer) return;
            if (id === null) {
              shakaPlayer.configure("abr.enabled", true);
              store.setAbrEnabled(true);
              store.setActiveVariantId(null);
            } else {
              shakaPlayer.configure("abr.enabled", false);
              const track = shakaPlayer.getVariantTracks().find((t: any) => t.id === id);
              if (track) shakaPlayer.selectVariantTrack(track, false);
              store.setAbrEnabled(false);
              store.setActiveVariantId(id);
            }
          },
        });
      } catch (err: any) {
        store.setEngineLoadError(err?.message ?? "Player failed to initialize.");
        shakaInitPromise = null;
        throw err;
      }
    })();

    return shakaInitPromise;
  };

  // Frees the buffered video. Picking the same file again then loads it at its saved spot,
  // where a file that is still loaded would start over.
  const releaseVideo = () => {
    loadedFileId = null;
    loadedVersionId = null;
    shakaPlayer?.unload().catch((err: unknown) => {
      logger.debug("A newer load replaced the video while it was being released", err);
    });
  };

  // A file of the other kind took over: stop this element, cancel pending
  // loads, and drop its claim on the shared media session.
  const releaseForeign = () => {
    loadSequenceCounter += 1;
    closeActiveSession();
    resumePrompt.value = null;
    pendingResumePosition = null;
    pendingRestored = false;
    loadedInstanceId = null;
    isStarting.value = false;
    videoRef.value?.pause();
    clearMediaSession();
    if (options.mediaKind === "video") releaseVideo();
  };

  const loadFile = async (
    file: MediaFileDto | null,
    instanceId: number | null,
    restored: boolean,
    startSeconds: number | null,
  ) => {
    // A deep link's start wins over the resume prompt; a restored session keeps its history.
    const linkedStart = restored ? null : startSeconds;
    const fileIsAudio = isAudioFile(file);
    if (file && (options.mediaKind === "audio") !== fileIsAudio) {
      releaseForeign();
      return;
    }

    const loadSequence = ++loadSequenceCounter;
    closeActiveSession();
    store.setEngineLoadError(null);
    resumePrompt.value = null;
    autoResumedAt.value = null;
    pendingResumePosition = null;
    pendingRestored = restored;
    isStarting.value = false;
    currentManifestUrl = "";
    store.setVariantTracks([]);
    store.setActiveVariantId(null);
    store.setAbrEnabled(true);

    if (!file || instanceId === null) {
      loadedInstanceId = null;
      loadedFileId = null;
      loadedVersionId = null;
      return;
    }

    const versionId = file.playbackVersionId ?? file.currentVersionId;
    if (loadedFileId === file.fileId && loadedVersionId === versionId && shakaPlayer) {
      loadedInstanceId = instanceId;
      if (videoRef.value) {
        videoRef.value.currentTime = linkedStart ?? 0;
        delayedPlay(videoRef.value, loadSequence);
      }
      updateMediaSession(file);
      return;
    }

    isStarting.value = !restored;

    try {
      await initShaka();
      if (!shakaPlayer) return;
      if (loadSequence !== loadSequenceCounter) return;

      // Left by the previous dashboard's engine when a page outside it was visited.
      const handover =
        options.mediaKind === "video" && !restored ? store.takeVideoHandover(instanceId) : null;

      const [manifestUrl, history] = await Promise.all([
        streamingApi.getManifest(file.playbackVersionId ?? file.currentVersionId),
        streamingApi.getHistoryByFile(file.fileId).catch(() => null),
      ]);

      if (!manifestUrl) {
        store.setEngineLoadError("Failed to resolve stream URL.");
        return;
      }
      if (loadSequence !== loadSequenceCounter) return;

      currentManifestUrl = manifestUrl;
      loadedInstanceId = instanceId;
      loadedFileId = file.fileId;
      loadedVersionId = versionId;
      shakaPlayer.configure("abr.enabled", true);

      const savedPosition = history?.positionSeconds ?? 0;

      if (restored) {
        await shakaPlayer.load(manifestUrl, savedPosition > 0 ? savedPosition : null);
      } else if (handover) {
        pendingRestored = !handover.playing;
        isStarting.value = handover.playing;
        await shakaPlayer.load(manifestUrl, handover.positionSeconds);
        if (loadSequence !== loadSequenceCounter) return;
        if (handover.playing) delayedPlay(videoRef.value, loadSequence);
      } else if (fileIsAudio) {
        await shakaPlayer.load(manifestUrl, linkedStart);
        if (loadSequence !== loadSequenceCounter) return;
        delayedPlay(videoRef.value, loadSequence);
      } else if (linkedStart === null && !options.asksToResume?.()) {
        // Shaka seeks to its own start time once metadata loads, so a seek made any earlier
        // is undone. Handing it the saved spot as that start time is the only reliable way.
        pendingLoadSequence = loadSequence;
        const savedSpot = resumableSpot(savedPosition, file.duration ?? history?.duration ?? null);
        const restart = savedSpot !== null && (options.consumeRestart?.(file.fileId) ?? false);
        const startAt = restart ? null : savedSpot;

        await shakaPlayer.load(manifestUrl, startAt);
        if (loadSequence !== loadSequenceCounter) return;
        autoResumedAt.value = startAt;
      } else {
        pendingLoadSequence = loadSequence;
        if (linkedStart === null && savedPosition > RESUME_MIN_SECONDS) {
          pendingResumePosition = savedPosition;
        }
        await shakaPlayer.load(manifestUrl, linkedStart);
      }

      syncVariantTracks();
      updateMediaSession(file);
    } catch (err: any) {
      if (loadSequence !== loadSequenceCounter) return;
      // Report the instance this load was for. loadedInstanceId is only set
      // after the manifest resolves, so it is stale or null on a failed load.
      const notFound = err?.status === 404 || (err?.code === 1001 && err?.data?.[1] === 404);
      if (notFound) {
        await store.reportUnavailable(instanceId);
        return;
      }
      store.setEngineLoadError(err?.message ?? "Failed to load stream.");
    }
  };

  const loadCurrent = () => {
    const playing = store.nowPlaying;

    requestedInstanceId = playing?.instanceId ?? null;
    void loadFile(
      playing?.file ?? null,
      requestedInstanceId,
      playing?.restored ?? false,
      playing?.startSeconds ?? null,
    );
  };

  const retryFailedLoad = () => {
    if (!loadError.value || !isActiveEngine()) return;

    loadedFileId = null;
    loadCurrent();
  };

  watch(
    [() => store.nowPlaying?.instanceId ?? null, () => options.isWanted?.() ?? true],
    ([instanceId, isWanted]) => {
      // Once loaded, a file stays loaded, so a closed video can pick up where it was.
      if (instanceId !== null && (!isWanted || instanceId === requestedInstanceId)) return;

      loadCurrent();
    },
    { immediate: true },
  );

  watch(
    () => store.playerDismissed,
    (dismissed) => {
      if (!dismissed || options.mediaKind !== "video") return;

      // Choosing a closed video again resumes it from its saved spot, like any other file.
      loadedFileId = null;
      if (!isStarting.value) return;

      // Closed before it got going: it must not start playing once it has loaded.
      loadSequenceCounter += 1;
      requestedInstanceId = null;
      isStarting.value = false;
    },
  );

  // The question goes away with the surface that asked it, and the saved spot still counts.
  watch(
    () => resumePrompt.value !== null && !options.asksToResume?.(),
    (isOrphaned) => {
      if (!isOrphaned || !resumePrompt.value || !videoRef.value) return;

      videoRef.value.currentTime = resumePrompt.value.positionSeconds;
      resumePrompt.value = null;
    },
  );

  // Both elements share one volume, so switching kinds never jumps loudness.
  watch(
    () => store.volume,
    (value) => {
      const element = videoRef.value;
      if (element && element.volume !== value) element.volume = value;
    },
  );

  // Vue clears the template ref before onUnmounted runs, so anything that reads the element
  // has to happen here.
  onBeforeUnmount(() => {
    const element = videoRef.value;
    const current = store.nowPlaying?.instanceId ?? null;
    if (
      options.mediaKind === "video" &&
      element &&
      current !== null &&
      loadedInstanceId === current
    ) {
      store.leaveVideo({
        instanceId: current,
        // An unanswered resume prompt still means the saved spot, not the start.
        positionSeconds: resumePrompt.value?.positionSeconds ?? element.currentTime,
        playing: !element.paused,
      });
    }
    closeActiveSession();
  });

  onUnmounted(async () => {
    clearMediaSession();
    disposeHistoryFlush();
    disposeEngine?.();
    stopRefreshTicker();
    if (shakaPlayer) {
      await shakaPlayer.destroy();
      shakaPlayer = null;
    }
  });

  return {
    isBuffering,
    loadError,
    playerReady,
    resumePrompt,
    autoResumedAt,
    isStarting: computed(() => isStarting.value && loadError.value === null),
    acceptResumePrompt,
    dismissResumePrompt,
    retryFailedLoad,
    flushListeningHistory: () => historyTracker.flush(),
    historyFailure: computed(() => historyTracker.failureMessage),
  };
};
