import type { ToastLevel } from "@/enums";
import type { ColorName, FontName, TabIconColor } from "@/stores/settings";

import { api } from "./client";

export interface AppearanceSettings {
  accentColor: ColorName;
  tabIconColor: TabIconColor;
  backgroundColor: string;
  backgroundImageKey: string | null;
  // ISO 8601
  backgroundImageUpdatedAt: string | null;
  backgroundImageOpacity: number;
  gridIconSize: number;
  listIconSize: number;
  backgroundBlurEnabled: boolean;
  backgroundBlurAmount: number;
  disableBlurOnMobile: boolean;
  transparencyEnabled: boolean;
  surfaceOpacity: number;
  thumbnailsEnabled: boolean;
  fontFamily: FontName;
  cornerRadius: number;
}

export interface BehaviorSettings {
  skipDeleteConfirmation: boolean;
  toastLevel: ToastLevel;
  allowAutoTagRegression: boolean;
  allowAutomaticMetadataOverwrite: boolean;
  autoPlaylistMinTracks: number;
  autoPlaylistMinArtistTracks: number;
  autoPlaylistMinAlbumTracks: number;
}

export interface NotesSettings {
  /** Where note editor uploads go; null means the default, "Notes/Attachments". */
  attachmentsFolderId: string | null;
}

export interface SidebarSettings {
  /** Paths of the pinned pages, in the order they show. */
  pinnedPages: string[];
}

export const settingsApi = {
  getHomeTimeZones: (): Promise<string[]> => api.get<string[]>("/settings/home/time-zones"),

  uploadBackgroundImage: (file: File): Promise<AppearanceSettings> => {
    const form = new FormData();
    form.append("file", file);

    return api.post<AppearanceSettings>("/settings/appearance/background-image", form);
  },

  deleteBackgroundImage: async (): Promise<void> => {
    await api.delete("/settings/appearance/background-image");
  },

  getAppearance: (): Promise<AppearanceSettings> =>
    api.get<AppearanceSettings>("/settings/appearance"),

  getBackgroundImageUrl: async (): Promise<string> => {
    const result = await api.get<{ url: string }>("/settings/appearance/background-image-url");
    return result.url;
  },

  getBehavior: (): Promise<BehaviorSettings> => api.get<BehaviorSettings>("/settings/behavior"),

  getNotes: (): Promise<NotesSettings> => api.get<NotesSettings>("/settings/notes"),

  updateNotes: (payload: NotesSettings): Promise<NotesSettings> =>
    api.put<NotesSettings>("/settings/notes", payload),

  getSidebar: (): Promise<SidebarSettings> => api.get<SidebarSettings>("/settings/sidebar"),

  updateSidebar: (payload: SidebarSettings): Promise<SidebarSettings> =>
    api.put<SidebarSettings>("/settings/sidebar", payload),

  updateAppearance: (payload: AppearanceSettings): Promise<AppearanceSettings> =>
    api.put<AppearanceSettings>("/settings/appearance", payload),

  updateBehavior: (payload: BehaviorSettings): Promise<BehaviorSettings> =>
    api.put<BehaviorSettings>("/settings/behavior", payload),
};
