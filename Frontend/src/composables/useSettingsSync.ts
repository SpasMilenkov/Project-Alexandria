import { useQuery } from "@pinia/colada";
import { watch } from "vue";

import type { AppearanceSettings, BehaviorSettings } from "@/api/settings";

import { useAppToast } from "@/composables/useAppToast";
import { useBackgroundImageSync } from "@/composables/useBackgroundImageSync";
import { updateAppearance, updateBehavior } from "@/mutations/settings";
import { appearanceSettings, behaviorSettings } from "@/queries/settings";
import { useSettingsStore } from "@/stores/settings";
import { logger } from "@/utils/logger";

const matchesServer = (values: BehaviorSettings, server: BehaviorSettings) =>
  (Object.keys(values) as (keyof BehaviorSettings)[]).every((key) => values[key] === server[key]);

export const useSettingsSync = () => {
  const store = useSettingsStore();
  const appToast = useAppToast();
  const { syncBackgroundImage } = useBackgroundImageSync();

  const appearanceQuery = useQuery(appearanceSettings());
  const behaviorQuery = useQuery(behaviorSettings());

  const appearanceMutation = updateAppearance();
  const behaviorMutation = updateBehavior();

  watch(
    () => appearanceQuery.data.value,
    async (data) => {
      if (!data) {
        return;
      }
      store.syncFromServer(data, store.getSettings);
      // Trigger SW cache check / seed after store has new key + timestamp
      await syncBackgroundImage(data.backgroundImageKey, data.backgroundImageUpdatedAt);
    },
    { immediate: true },
  );

  watch(
    () => behaviorQuery.data.value,
    (data) => {
      if (data) {
        store.syncBehaviorFromServer(data);
      }
    },
    { immediate: true },
  );

  const saveAppearance = (values: AppearanceSettings) => appearanceMutation.mutateAsync(values);

  // The auto-playlist minimums live only on the server. A save sent before they load would
  // write the defaults back, and the next sweep would delete playlists kept by the real values.
  // Loading the server values also sets the store, which fires the sections' watchers: a save
  // that matches the server is skipped, so it doesn't mark the library for another sweep. While
  // another save is in flight the server copy is stale, so nothing is skipped then.
  const saveBehavior = async (values: BehaviorSettings) => {
    const server = behaviorQuery.data.value;
    if (!server) {
      logger.warn("Behavior settings not saved: the server values haven't loaded yet");
      appToast.error(
        "Couldn't save the setting",
        "Your settings haven't loaded from the server yet. Try again in a moment.",
      );
      void behaviorQuery.refetch();
      return;
    }

    if (!behaviorMutation.isLoading.value && matchesServer(values, server)) return;

    await behaviorMutation.mutateAsync(values);
  };

  return {
    appearanceError: appearanceQuery.error,
    behaviorError: behaviorQuery.error,
    isLoadingAppearance: appearanceQuery.isLoading,
    isLoadingBehavior: behaviorQuery.isLoading,
    isSavingAppearance: appearanceMutation.isLoading,
    isSavingBehavior: behaviorMutation.isLoading,
    saveAppearance,
    saveBehavior,
  };
};
