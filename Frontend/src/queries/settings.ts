import { defineQueryOptions } from "@pinia/colada";

import { settingsApi } from "@/api/settings";

export const SETTINGS_QUERY_KEYS = {
  appearance: () => [...SETTINGS_QUERY_KEYS.root, "appearance"],
  behavior: () => [...SETTINGS_QUERY_KEYS.root, "behavior"],
  notes: () => [...SETTINGS_QUERY_KEYS.root, "notes"],
  root: ["settings"] as const,
  sidebar: () => [...SETTINGS_QUERY_KEYS.root, "sidebar"],
};

export const appearanceSettings = defineQueryOptions(() => ({
  key: SETTINGS_QUERY_KEYS.appearance(),
  query: () => settingsApi.getAppearance(),
  staleTime: 60000,
}));

export const behaviorSettings = defineQueryOptions(() => ({
  key: SETTINGS_QUERY_KEYS.behavior(),
  query: () => settingsApi.getBehavior(),
  staleTime: 60000,
}));

export const notesSettings = defineQueryOptions(() => ({
  key: SETTINGS_QUERY_KEYS.notes(),
  query: () => settingsApi.getNotes(),
  staleTime: 60000,
}));

export const sidebarSettings = defineQueryOptions(() => ({
  key: SETTINGS_QUERY_KEYS.sidebar(),
  query: () => settingsApi.getSidebar(),
  // Coming back to a tab shows what was pinned in another one or on another device.
  staleTime: 0,
}));
