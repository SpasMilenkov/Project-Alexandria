// oxlint-disable max-statements
import { acceptHMRUpdate, defineStore } from "pinia";
import { computed, ref } from "vue";

import type { AppearanceSettings, BehaviorSettings } from "@/api/settings";

import { ToastLevel } from "@/enums";
import { releaseBackgroundImageObjectUrl } from "@/features/appearance/background-image";
import { clamp } from "@/utils/math";

export const AVAILABLE_COLORS = [
  { name: "red", value: "239 68 68" },
  { name: "orange", value: "249 115 22" },
  { name: "amber", value: "245 158 11" },
  { name: "yellow", value: "234 179 8" },
  { name: "lime", value: "132 204 22" },
  { name: "green", value: "34 197 94" },
  { name: "emerald", value: "16 185 129" },
  { name: "teal", value: "20 184 166" },
  { name: "cyan", value: "6 182 212" },
  { name: "sky", value: "14 165 233" },
  { name: "blue", value: "59 130 246" },
  { name: "indigo", value: "99 102 241" },
  { name: "violet", value: "139 92 246" },
  { name: "purple", value: "168 85 247" },
  { name: "fuchsia", value: "217 70 239" },
  { name: "pink", value: "236 72 153" },
  { name: "rose", value: "244 63 94" },
] as const;

export type ColorName = (typeof AVAILABLE_COLORS)[number]["name"];

export const TAB_ICON_MATCH_ACCENT = "accent";

export type TabIconColor = ColorName | typeof TAB_ICON_MATCH_ACCENT;

export const AVAILABLE_FONTS = [
  { label: "System", name: "system" },
  { label: "Serif", name: "serif" },
  { label: "Mono", name: "mono" },
] as const;

export type FontName = (typeof AVAILABLE_FONTS)[number]["name"];

const FONT_STACKS: Record<FontName, string> = {
  mono: 'ui-monospace, "Cascadia Mono", "JetBrains Mono", Menlo, Consolas, monospace',
  serif: 'Georgia, "Times New Roman", "Nimbus Roman", serif',
  system:
    'ui-sans-serif, system-ui, -apple-system, "Segoe UI", Roboto, "Helvetica Neue", Arial, sans-serif',
};

export const resolveFontStack = (name: string): string =>
  FONT_STACKS[name as FontName] ?? FONT_STACKS.system;

export interface BackgroundPreset {
  name: string;
  label: string;
  description: string;
  mode: "light" | "dark" | "both";
  lightValue: string;
  darkValue: string;
  lightSwatch: string;
  darkSwatch: string;
}

export const AVAILABLE_BACKGROUNDS: BackgroundPreset[] = [
  {
    darkSwatch: "#09090b",
    darkValue: "",
    description: "Your theme's default background",
    label: "Default",
    lightSwatch: "#ffffff",
    lightValue: "",
    mode: "both",
    name: "system",
  },
  {
    darkSwatch: "#1c1814",
    darkValue: "#1c1814",
    description: "Warm aged paper",
    label: "Parchment",
    lightSwatch: "#faf7f0",
    lightValue: "#faf7f0",
    mode: "light",
    name: "parchment",
  },
  {
    darkSwatch: "#1a1a14",
    darkValue: "#1a1a14",
    description: "Soft off-white",
    label: "Cream",
    lightSwatch: "#fdfcf8",
    lightValue: "#fdfcf8",
    mode: "light",
    name: "cream",
  },
  {
    darkSwatch: "#141210",
    darkValue: "#141210",
    description: "Classic grey newsprint",
    label: "Newsprint",
    lightSwatch: "#efece4",
    lightValue: "#efece4",
    mode: "light",
    name: "newsprint",
  },
  {
    darkSwatch: "#1e1b16",
    darkValue: "#1e1b16",
    description: "Natural fabric tone",
    label: "Linen",
    lightSwatch: "#f8f4ed",
    lightValue: "#f8f4ed",
    mode: "light",
    name: "linen",
  },
  {
    darkSwatch: "#08090d",
    darkValue: "#08090d",
    description: "Deep cool black",
    label: "Midnight",
    lightSwatch: "#f0f2f5",
    lightValue: "#f0f2f5",
    mode: "dark",
    name: "midnight",
  },
  {
    darkSwatch: "#111110",
    darkValue: "#111110",
    description: "Warm dark grey",
    label: "Charcoal",
    lightSwatch: "#f2f2f0",
    lightValue: "#f2f2f0",
    mode: "dark",
    name: "charcoal",
  },
  {
    darkSwatch: "#0b0d14",
    darkValue: "#0b0d14",
    description: "Desaturated navy — like quality book covers",
    label: "Ink",
    lightSwatch: "#f0f2f6",
    lightValue: "#f0f2f6",
    mode: "dark",
    name: "ink",
  },
  {
    darkSwatch: "#0f1117",
    darkValue: "#0f1117",
    description: "Clean slate",
    label: "Cool",
    lightSwatch: "#f4f6f9",
    lightValue: "#f4f6f9",
    mode: "both",
    name: "cool",
  },
];

export type BackgroundName = string;

export const TOAST_LEVELS = [
  {
    description: "Success, errors, info — the full play-by-play",
    icon: "i-lucide-bell-ring",
    label: "Tell me everything",
    value: ToastLevel.All,
  },
  {
    description: "Stay quiet unless something actually goes wrong",
    icon: "i-lucide-bell-dot",
    label: "Only when it hurts",
    value: ToastLevel.ErrorsOnly,
  },
  {
    description:
      "No notifications at all. (Critical operations such as login, uploads and file restoration are always shown.)",
    icon: "i-lucide-bell-off",
    label: "Zen mode",
    value: ToastLevel.Silent,
  },
] as const;

export interface UserSettings {
  accentColor: ColorName;
  tabIconColor: TabIconColor;
  backgroundColor: string;
  backgroundImageKey: string | null;
  backgroundImageUpdatedAt: string | null;
  backgroundImageOpacity: number;
  frostDisabledOnMobile: boolean;
  frostEnabled: boolean;
  frostStrength: number;
  transparencyEnabled: boolean;
  surfaceOpacity: number;
  thumbnailsEnabled: boolean;
  fontFamily: FontName;
  cornerRadius: number;
  gridIconSize: number;
  listIconSize: number;
  skipDeleteConfirmation: boolean;
  toastLevel: ToastLevel;
  allowAutoTagRegression: boolean;
  allowAutomaticMetadataOverwrite: boolean;
  autoPlaylistMinTracks: number;
  autoPlaylistMinArtistTracks: number;
  autoPlaylistMinAlbumTracks: number;
}
const DEFAULT_ACCENT_COLOR = "emerald";
const DEFAULT_TAB_ICON_COLOR: TabIconColor = TAB_ICON_MATCH_ACCENT;
const DEFAULT_BACKGROUND = "cream";
const DEFAULT_BACKGROUND_IMAGE = null;
const DEFAULT_BACKGROUND_IMAGE_OPACITY = 0.35;
const DEFAULT_FROST_ENABLED = true;
const DEFAULT_FROST_STRENGTH = 8;
const DEFAULT_FROST_DISABLED_ON_MOBILE = false;
const DEFAULT_TRANSPARENCY_ENABLED = true;
const DEFAULT_SURFACE_OPACITY = 60;
const DEFAULT_THUMBNAILS_ENABLED = true;
const DEFAULT_FONT_FAMILY: FontName = "system";
const DEFAULT_CORNER_RADIUS = 0.25;
const DEFAULT_GRID_ICON_SIZE = 48;
const DEFAULT_LIST_ICON_SIZE = 20;
const DEFAULT_SKIP_DELETE_CONFIRMATION = false;
const DEFAULT_TOAST_LEVEL = ToastLevel.All;
const DEFAULT_ALLOW_AUTO_TAG_REGRESSION = false;
const DEFAULT_ALLOW_AUTOMATIC_METADATA_OVERWRITE = false;
const DEFAULT_AUTO_PLAYLIST_MIN_TRACKS = 10;
const DEFAULT_AUTO_PLAYLIST_MIN_ARTIST_TRACKS = 2;
const DEFAULT_AUTO_PLAYLIST_MIN_ALBUM_TRACKS = 2;
const DEFAULT_UI_STATE = {
  isAppearanceSectionOpen: true,
  isAutoTaggingSectionOpen: true,
  isAutoPlaylistsSectionOpen: true,
  isBehaviorSectionOpen: true,
  isNotesSectionOpen: true,
  isSystemTagsVisible: false,
  isPinnedSectionOpen: true,
  isLibrarySectionOpen: true,
  isMediaSectionOpen: true,
  isAdminSectionOpen: true,
  isCameraSettingsOpen: false,
};

export const MAX_BACKGROUND_IMAGE_BYTES = 4 * 1024 * 1024;

export const useSettingsStore = defineStore(
  "settings",
  // oxlint-disable-next-line max-lines-per-function
  () => {
    const accentColor = ref<ColorName>(DEFAULT_ACCENT_COLOR);
    const tabIconColor = ref<TabIconColor>(DEFAULT_TAB_ICON_COLOR);
    const backgroundColor = ref<string>(DEFAULT_BACKGROUND);
    const backgroundImageKey = ref<string | null>(null);
    const backgroundImageUpdatedAt = ref<string | null>(null);
    const backgroundImage = ref<string | null>(null); // Runtime-only blob URL
    const backgroundImageOpacity = ref<number>(DEFAULT_BACKGROUND_IMAGE_OPACITY);
    const frostEnabled = ref<boolean>(DEFAULT_FROST_ENABLED);
    const frostStrength = ref<number>(DEFAULT_FROST_STRENGTH);
    const frostDisabledOnMobile = ref<boolean>(DEFAULT_FROST_DISABLED_ON_MOBILE);
    const transparencyEnabled = ref<boolean>(DEFAULT_TRANSPARENCY_ENABLED);
    const surfaceOpacity = ref<number>(DEFAULT_SURFACE_OPACITY);
    const thumbnailsEnabled = ref<boolean>(DEFAULT_THUMBNAILS_ENABLED);
    const fontFamily = ref<FontName>(DEFAULT_FONT_FAMILY);
    const cornerRadius = ref<number>(DEFAULT_CORNER_RADIUS);
    const gridIconSize = ref(DEFAULT_GRID_ICON_SIZE);
    const listIconSize = ref(DEFAULT_LIST_ICON_SIZE);
    const skipDeleteConfirmation = ref(DEFAULT_SKIP_DELETE_CONFIRMATION);
    const toastLevel = ref<ToastLevel>(DEFAULT_TOAST_LEVEL);
    const allowAutoTagRegression = ref(DEFAULT_ALLOW_AUTO_TAG_REGRESSION);
    const allowAutomaticMetadataOverwrite = ref(DEFAULT_ALLOW_AUTOMATIC_METADATA_OVERWRITE);
    const autoPlaylistMinTracks = ref(DEFAULT_AUTO_PLAYLIST_MIN_TRACKS);
    const autoPlaylistMinArtistTracks = ref(DEFAULT_AUTO_PLAYLIST_MIN_ARTIST_TRACKS);
    const autoPlaylistMinAlbumTracks = ref(DEFAULT_AUTO_PLAYLIST_MIN_ALBUM_TRACKS);
    const isAppearanceSectionOpen = ref(DEFAULT_UI_STATE.isAppearanceSectionOpen);
    const isBehaviorSectionOpen = ref(DEFAULT_UI_STATE.isBehaviorSectionOpen);
    const isAutoTaggingSectionOpen = ref(DEFAULT_UI_STATE.isAutoTaggingSectionOpen);
    const isAutoPlaylistsSectionOpen = ref(DEFAULT_UI_STATE.isAutoPlaylistsSectionOpen);
    const isNotesSectionOpen = ref(DEFAULT_UI_STATE.isNotesSectionOpen);
    const isSystemTagsVisible = ref(DEFAULT_UI_STATE.isSystemTagsVisible);
    const isPinnedSectionOpen = ref(DEFAULT_UI_STATE.isPinnedSectionOpen);
    const isLibrarySectionOpen = ref(DEFAULT_UI_STATE.isLibrarySectionOpen);
    const isMediaSectionOpen = ref(DEFAULT_UI_STATE.isMediaSectionOpen);
    const isAdminSectionOpen = ref(DEFAULT_UI_STATE.isAdminSectionOpen);
    const isCameraSettingsOpen = ref(DEFAULT_UI_STATE.isCameraSettingsOpen);

    // Getters
    const getSettings = computed((): UserSettings => ({
      accentColor: accentColor.value,
      tabIconColor: tabIconColor.value,
      backgroundColor: backgroundColor.value,
      backgroundImageKey: backgroundImageKey.value,
      backgroundImageOpacity: backgroundImageOpacity.value,
      backgroundImageUpdatedAt: backgroundImageUpdatedAt.value,
      frostDisabledOnMobile: frostDisabledOnMobile.value,
      frostEnabled: frostEnabled.value,
      frostStrength: frostStrength.value,
      transparencyEnabled: transparencyEnabled.value,
      surfaceOpacity: surfaceOpacity.value,
      thumbnailsEnabled: thumbnailsEnabled.value,
      fontFamily: fontFamily.value,
      cornerRadius: cornerRadius.value,
      gridIconSize: gridIconSize.value,
      listIconSize: listIconSize.value,
      skipDeleteConfirmation: skipDeleteConfirmation.value,
      toastLevel: toastLevel.value,
      allowAutoTagRegression: allowAutoTagRegression.value,
      allowAutomaticMetadataOverwrite: allowAutomaticMetadataOverwrite.value,
      autoPlaylistMinTracks: autoPlaylistMinTracks.value,
      autoPlaylistMinArtistTracks: autoPlaylistMinArtistTracks.value,
      autoPlaylistMinAlbumTracks: autoPlaylistMinAlbumTracks.value,
    }));

    const getCurrentBackgroundPreset = computed(
      () =>
        AVAILABLE_BACKGROUNDS.find((b) => b.name === backgroundColor.value) ??
        AVAILABLE_BACKGROUNDS[0],
    );
    const hasBackgroundImage = computed(() => Boolean(backgroundImageKey.value));

    const isAppearanceModified = computed(
      () =>
        accentColor.value !== DEFAULT_ACCENT_COLOR ||
        tabIconColor.value !== DEFAULT_TAB_ICON_COLOR ||
        backgroundColor.value !== DEFAULT_BACKGROUND ||
        backgroundImageKey.value !== DEFAULT_BACKGROUND_IMAGE ||
        backgroundImageOpacity.value !== DEFAULT_BACKGROUND_IMAGE_OPACITY ||
        frostEnabled.value !== DEFAULT_FROST_ENABLED ||
        frostStrength.value !== DEFAULT_FROST_STRENGTH ||
        frostDisabledOnMobile.value !== DEFAULT_FROST_DISABLED_ON_MOBILE ||
        transparencyEnabled.value !== DEFAULT_TRANSPARENCY_ENABLED ||
        surfaceOpacity.value !== DEFAULT_SURFACE_OPACITY ||
        thumbnailsEnabled.value !== DEFAULT_THUMBNAILS_ENABLED ||
        fontFamily.value !== DEFAULT_FONT_FAMILY ||
        cornerRadius.value !== DEFAULT_CORNER_RADIUS ||
        gridIconSize.value !== DEFAULT_GRID_ICON_SIZE ||
        listIconSize.value !== DEFAULT_LIST_ICON_SIZE,
    );
    const isBehaviorModified = computed(
      () =>
        skipDeleteConfirmation.value !== DEFAULT_SKIP_DELETE_CONFIRMATION ||
        toastLevel.value !== DEFAULT_TOAST_LEVEL,
    );
    const isAutoTaggingModified = computed(
      () =>
        allowAutoTagRegression.value !== DEFAULT_ALLOW_AUTO_TAG_REGRESSION ||
        allowAutomaticMetadataOverwrite.value !== DEFAULT_ALLOW_AUTOMATIC_METADATA_OVERWRITE,
    );
    const isAutoPlaylistsModified = computed(
      () =>
        autoPlaylistMinTracks.value !== DEFAULT_AUTO_PLAYLIST_MIN_TRACKS ||
        autoPlaylistMinArtistTracks.value !== DEFAULT_AUTO_PLAYLIST_MIN_ARTIST_TRACKS ||
        autoPlaylistMinAlbumTracks.value !== DEFAULT_AUTO_PLAYLIST_MIN_ALBUM_TRACKS,
    );

    // Server wire shape for PUT /settings/appearance (field names differ from
    // the local frost/transparency names).
    const getAppearanceSettings = computed((): AppearanceSettings => ({
      accentColor: accentColor.value,
      backgroundBlurAmount: frostStrength.value,
      backgroundBlurEnabled: frostEnabled.value,
      backgroundColor: backgroundColor.value,
      backgroundImageKey: backgroundImageKey.value,
      backgroundImageOpacity: backgroundImageOpacity.value,
      backgroundImageUpdatedAt: backgroundImageUpdatedAt.value,
      disableBlurOnMobile: frostDisabledOnMobile.value,
      gridIconSize: gridIconSize.value,
      listIconSize: listIconSize.value,
      surfaceOpacity: surfaceOpacity.value,
      thumbnailsEnabled: thumbnailsEnabled.value,
      fontFamily: fontFamily.value,
      cornerRadius: cornerRadius.value,
      tabIconColor: tabIconColor.value,
      transparencyEnabled: transparencyEnabled.value,
    }));

    // Actions
    const setAccentColor = (v: ColorName) => {
      accentColor.value = v;
    };
    // Older servers and stale payloads may omit the field, so anything unknown falls back to the accent.
    const setTabIconColor = (v: TabIconColor | undefined) => {
      if (v === undefined) {
        tabIconColor.value = DEFAULT_TAB_ICON_COLOR;
        return;
      }

      const known = v === TAB_ICON_MATCH_ACCENT || AVAILABLE_COLORS.some((c) => c.name === v);
      tabIconColor.value = known ? v : DEFAULT_TAB_ICON_COLOR;
    };
    const setBackgroundColor = (v: string) => {
      if (AVAILABLE_BACKGROUNDS.some((b) => b.name === v)) {
        backgroundColor.value = v;
      }
    };
    const setBackgroundImage = (v: string | null) => {
      backgroundImage.value = v;
    };
    const setBackgroundImageOpacity = (v: number) => {
      backgroundImageOpacity.value = clamp(v, 0.1, 0.65);
    };
    const setFrostEnabled = (v: boolean) => {
      frostEnabled.value = v;
    };
    const setFrostStrength = (v: number) => {
      frostStrength.value = clamp(Math.round(v), 0, 24);
    };
    const setFrostDisabledOnMobile = (v: boolean) => {
      frostDisabledOnMobile.value = v;
    };
    const setTransparencyEnabled = (v: boolean) => {
      transparencyEnabled.value = v;
    };
    const setSurfaceOpacity = (v: number) => {
      surfaceOpacity.value = clamp(Math.round(v), 10, 95);
    };
    const setThumbnailsEnabled = (v: boolean) => {
      thumbnailsEnabled.value = v;
    };
    const setFontFamily = (v: FontName) => {
      if (AVAILABLE_FONTS.some((f) => f.name === v)) {
        fontFamily.value = v;
      }
    };
    const setCornerRadius = (v: number) => {
      cornerRadius.value = clamp(Math.round(v * 100) / 100, 0, 1);
    };
    const clearBackgroundImage = () => {
      releaseBackgroundImageObjectUrl();
      backgroundImage.value = null;
      backgroundImageKey.value = null;
      backgroundImageUpdatedAt.value = null;
    };
    const setGridIconSize = (v: number) => {
      gridIconSize.value = clamp(v, 12, 64);
    };
    const setListIconSize = (v: number) => {
      listIconSize.value = clamp(v, 12, 64);
    };
    const setSkipDeleteConfirmation = (v: boolean) => {
      skipDeleteConfirmation.value = v;
    };
    const setToastLevel = (v: ToastLevel) => {
      toastLevel.value = v;
    };
    const setAllowAutoTagRegression = (v: boolean) => {
      allowAutoTagRegression.value = v;
    };
    const setAllowAutomaticMetadataOverwrite = (v: boolean) => {
      allowAutomaticMetadataOverwrite.value = v;
    };
    const setAutoPlaylistMinTracks = (v: number) => {
      autoPlaylistMinTracks.value = v;
    };
    const setAutoPlaylistMinArtistTracks = (v: number) => {
      autoPlaylistMinArtistTracks.value = v;
    };
    const setAutoPlaylistMinAlbumTracks = (v: number) => {
      autoPlaylistMinAlbumTracks.value = v;
    };
    const setAppearanceSectionOpen = (v: boolean) => {
      isAppearanceSectionOpen.value = v;
    };
    const setBehaviorSectionOpen = (v: boolean) => {
      isBehaviorSectionOpen.value = v;
    };
    const setAutoTaggingSectionOpen = (v: boolean) => {
      isAutoTaggingSectionOpen.value = v;
    };
    const setAutoPlaylistsSectionOpen = (v: boolean) => {
      isAutoPlaylistsSectionOpen.value = v;
    };
    const setNotesSectionOpen = (v: boolean) => {
      isNotesSectionOpen.value = v;
    };
    const setSystemTagsVisible = (v: boolean) => {
      isSystemTagsVisible.value = v;
    };

    const setPinnedSectionOpen = (v: boolean) => {
      isPinnedSectionOpen.value = v;
    };

    const setLibrarySectionOpen = (v: boolean) => {
      isLibrarySectionOpen.value = v;
    };

    const setMediaSectionOpen = (v: boolean) => {
      isMediaSectionOpen.value = v;
    };

    const setAdminSectionOpen = (v: boolean) => {
      isAdminSectionOpen.value = v;
    };

    const setCameraSettingsOpen = (v: boolean) => {
      isCameraSettingsOpen.value = v;
    };

    const syncAppearanceFromServer = (appearance: AppearanceSettings) => {
      setAccentColor(appearance.accentColor);
      setTabIconColor(appearance.tabIconColor);
      setBackgroundColor(appearance.backgroundColor);
      backgroundImageKey.value = appearance.backgroundImageKey;
      backgroundImageUpdatedAt.value = appearance.backgroundImageUpdatedAt;
      setBackgroundImageOpacity(appearance.backgroundImageOpacity);
      setGridIconSize(appearance.gridIconSize);
      setListIconSize(appearance.listIconSize);
      setFrostEnabled(appearance.backgroundBlurEnabled);
      setFrostStrength(appearance.backgroundBlurAmount);
      setFrostDisabledOnMobile(appearance.disableBlurOnMobile);
      setTransparencyEnabled(appearance.transparencyEnabled);
      setSurfaceOpacity(appearance.surfaceOpacity);
      setThumbnailsEnabled(appearance.thumbnailsEnabled);
      setFontFamily(appearance.fontFamily);
      setCornerRadius(appearance.cornerRadius);
    };

    const syncBehaviorFromServer = (behavior: BehaviorSettings) => {
      setSkipDeleteConfirmation(behavior.skipDeleteConfirmation);
      setToastLevel(behavior.toastLevel);
      setAllowAutoTagRegression(behavior.allowAutoTagRegression);
      setAllowAutomaticMetadataOverwrite(behavior.allowAutomaticMetadataOverwrite);
      setAutoPlaylistMinTracks(behavior.autoPlaylistMinTracks);
      setAutoPlaylistMinArtistTracks(behavior.autoPlaylistMinArtistTracks);
      setAutoPlaylistMinAlbumTracks(behavior.autoPlaylistMinAlbumTracks);
    };

    const syncFromServer = (appearance: AppearanceSettings, behavior: BehaviorSettings) => {
      syncAppearanceFromServer(appearance);
      syncBehaviorFromServer(behavior);
    };
    const updateSettings = (settings: Partial<UserSettings>) => {
      if (settings.accentColor !== undefined) {
        setAccentColor(settings.accentColor);
      }
      if (settings.tabIconColor !== undefined) {
        setTabIconColor(settings.tabIconColor);
      }
      if (settings.backgroundColor !== undefined) {
        setBackgroundColor(settings.backgroundColor);
      }
      if (settings.backgroundImageOpacity !== undefined) {
        setBackgroundImageOpacity(settings.backgroundImageOpacity);
      }
      if (settings.frostEnabled !== undefined) {
        setFrostEnabled(settings.frostEnabled);
      }
      if (settings.frostStrength !== undefined) {
        setFrostStrength(settings.frostStrength);
      }
      if (settings.frostDisabledOnMobile !== undefined) {
        setFrostDisabledOnMobile(settings.frostDisabledOnMobile);
      }
      if (settings.transparencyEnabled !== undefined) {
        setTransparencyEnabled(settings.transparencyEnabled);
      }
      if (settings.surfaceOpacity !== undefined) {
        setSurfaceOpacity(settings.surfaceOpacity);
      }
      if (settings.thumbnailsEnabled !== undefined) {
        setThumbnailsEnabled(settings.thumbnailsEnabled);
      }
      if (settings.fontFamily !== undefined) {
        setFontFamily(settings.fontFamily);
      }
      if (settings.cornerRadius !== undefined) {
        setCornerRadius(settings.cornerRadius);
      }
      if (settings.gridIconSize !== undefined) {
        setGridIconSize(settings.gridIconSize);
      }
      if (settings.listIconSize !== undefined) {
        setListIconSize(settings.listIconSize);
      }
      if (settings.skipDeleteConfirmation !== undefined) {
        setSkipDeleteConfirmation(settings.skipDeleteConfirmation);
      }
      if (settings.toastLevel !== undefined) {
        setToastLevel(settings.toastLevel);
      }
      if (settings.allowAutoTagRegression !== undefined) {
        setAllowAutoTagRegression(settings.allowAutoTagRegression);
      }
      if (settings.allowAutomaticMetadataOverwrite !== undefined) {
        setAllowAutomaticMetadataOverwrite(settings.allowAutomaticMetadataOverwrite);
      }
      if (settings.autoPlaylistMinTracks !== undefined) {
        setAutoPlaylistMinTracks(settings.autoPlaylistMinTracks);
      }
      if (settings.autoPlaylistMinArtistTracks !== undefined) {
        setAutoPlaylistMinArtistTracks(settings.autoPlaylistMinArtistTracks);
      }
      if (settings.autoPlaylistMinAlbumTracks !== undefined) {
        setAutoPlaylistMinAlbumTracks(settings.autoPlaylistMinAlbumTracks);
      }
    };

    const resetSettings = () => {
      accentColor.value = DEFAULT_ACCENT_COLOR;
      tabIconColor.value = DEFAULT_TAB_ICON_COLOR;
      backgroundColor.value = DEFAULT_BACKGROUND;
      clearBackgroundImage();
      backgroundImageOpacity.value = DEFAULT_BACKGROUND_IMAGE_OPACITY;
      frostEnabled.value = DEFAULT_FROST_ENABLED;
      frostStrength.value = DEFAULT_FROST_STRENGTH;
      frostDisabledOnMobile.value = DEFAULT_FROST_DISABLED_ON_MOBILE;
      transparencyEnabled.value = DEFAULT_TRANSPARENCY_ENABLED;
      surfaceOpacity.value = DEFAULT_SURFACE_OPACITY;
      thumbnailsEnabled.value = DEFAULT_THUMBNAILS_ENABLED;
      fontFamily.value = DEFAULT_FONT_FAMILY;
      cornerRadius.value = DEFAULT_CORNER_RADIUS;
      gridIconSize.value = DEFAULT_GRID_ICON_SIZE;
      listIconSize.value = DEFAULT_LIST_ICON_SIZE;
      skipDeleteConfirmation.value = DEFAULT_SKIP_DELETE_CONFIRMATION;
      toastLevel.value = DEFAULT_TOAST_LEVEL;
      allowAutoTagRegression.value = DEFAULT_ALLOW_AUTO_TAG_REGRESSION;
      allowAutomaticMetadataOverwrite.value = DEFAULT_ALLOW_AUTOMATIC_METADATA_OVERWRITE;
      autoPlaylistMinTracks.value = DEFAULT_AUTO_PLAYLIST_MIN_TRACKS;
      autoPlaylistMinArtistTracks.value = DEFAULT_AUTO_PLAYLIST_MIN_ARTIST_TRACKS;
      autoPlaylistMinAlbumTracks.value = DEFAULT_AUTO_PLAYLIST_MIN_ALBUM_TRACKS;
    };

    const resetAppearanceSettings = () => {
      accentColor.value = DEFAULT_ACCENT_COLOR;
      tabIconColor.value = DEFAULT_TAB_ICON_COLOR;
      backgroundColor.value = DEFAULT_BACKGROUND;
      clearBackgroundImage();
      backgroundImageOpacity.value = DEFAULT_BACKGROUND_IMAGE_OPACITY;
      frostEnabled.value = DEFAULT_FROST_ENABLED;
      frostStrength.value = DEFAULT_FROST_STRENGTH;
      frostDisabledOnMobile.value = DEFAULT_FROST_DISABLED_ON_MOBILE;
      transparencyEnabled.value = DEFAULT_TRANSPARENCY_ENABLED;
      surfaceOpacity.value = DEFAULT_SURFACE_OPACITY;
      thumbnailsEnabled.value = DEFAULT_THUMBNAILS_ENABLED;
      fontFamily.value = DEFAULT_FONT_FAMILY;
      cornerRadius.value = DEFAULT_CORNER_RADIUS;
      gridIconSize.value = DEFAULT_GRID_ICON_SIZE;
      listIconSize.value = DEFAULT_LIST_ICON_SIZE;
    };

    const resetBehaviorSettings = () => {
      skipDeleteConfirmation.value = DEFAULT_SKIP_DELETE_CONFIRMATION;
      toastLevel.value = DEFAULT_TOAST_LEVEL;
    };

    const resetAutoTaggingSettings = () => {
      allowAutoTagRegression.value = DEFAULT_ALLOW_AUTO_TAG_REGRESSION;
      allowAutomaticMetadataOverwrite.value = DEFAULT_ALLOW_AUTOMATIC_METADATA_OVERWRITE;
    };

    const resetAutoPlaylistSettings = () => {
      autoPlaylistMinTracks.value = DEFAULT_AUTO_PLAYLIST_MIN_TRACKS;
      autoPlaylistMinArtistTracks.value = DEFAULT_AUTO_PLAYLIST_MIN_ARTIST_TRACKS;
      autoPlaylistMinAlbumTracks.value = DEFAULT_AUTO_PLAYLIST_MIN_ALBUM_TRACKS;
    };

    const resetUIState = () => {
      isAppearanceSectionOpen.value = DEFAULT_UI_STATE.isAppearanceSectionOpen;
      isBehaviorSectionOpen.value = DEFAULT_UI_STATE.isBehaviorSectionOpen;
      isAutoTaggingSectionOpen.value = DEFAULT_UI_STATE.isAutoTaggingSectionOpen;
      isAutoPlaylistsSectionOpen.value = DEFAULT_UI_STATE.isAutoPlaylistsSectionOpen;
      isNotesSectionOpen.value = DEFAULT_UI_STATE.isNotesSectionOpen;
      isSystemTagsVisible.value = DEFAULT_UI_STATE.isSystemTagsVisible;
      isPinnedSectionOpen.value = DEFAULT_UI_STATE.isPinnedSectionOpen;
      isLibrarySectionOpen.value = DEFAULT_UI_STATE.isLibrarySectionOpen;
      isMediaSectionOpen.value = DEFAULT_UI_STATE.isMediaSectionOpen;
      isAdminSectionOpen.value = DEFAULT_UI_STATE.isAdminSectionOpen;
      isCameraSettingsOpen.value = DEFAULT_UI_STATE.isCameraSettingsOpen;
    };

    const resetSessionState = () => {
      resetSettings();
      resetUIState();
    };

    return {
      AVAILABLE_BACKGROUNDS,
      AVAILABLE_COLORS,
      AVAILABLE_FONTS,
      accentColor,
      allowAutoTagRegression,
      allowAutomaticMetadataOverwrite,
      autoPlaylistMinTracks,
      autoPlaylistMinArtistTracks,
      autoPlaylistMinAlbumTracks,
      backgroundColor,
      backgroundImage,
      backgroundImageKey,
      backgroundImageOpacity,
      backgroundImageUpdatedAt,
      clearBackgroundImage,
      frostDisabledOnMobile,
      frostEnabled,
      frostStrength,
      transparencyEnabled,
      surfaceOpacity,
      thumbnailsEnabled,
      fontFamily,
      cornerRadius,
      setFontFamily,
      setCornerRadius,
      getAppearanceSettings,
      getCurrentBackgroundPreset,
      getSettings,
      gridIconSize,
      hasBackgroundImage,
      isAppearanceModified,
      isAutoTaggingModified,
      isAutoPlaylistsModified,
      isBehaviorModified,
      isAppearanceSectionOpen,
      isAutoTaggingSectionOpen,
      isAutoPlaylistsSectionOpen,
      isNotesSectionOpen,
      isBehaviorSectionOpen,
      isSystemTagsVisible,
      isPinnedSectionOpen,
      isLibrarySectionOpen,
      isMediaSectionOpen,
      isAdminSectionOpen,
      isCameraSettingsOpen,
      listIconSize,
      resetAppearanceSettings,
      resetAutoPlaylistSettings,
      resetAutoTaggingSettings,
      resetBehaviorSettings,
      resetSettings,
      resetSessionState,
      resetUIState,
      setAccentColor,
      setTabIconColor,
      setAllowAutoTagRegression,
      setAllowAutomaticMetadataOverwrite,
      setAutoPlaylistMinTracks,
      setAutoPlaylistMinArtistTracks,
      setAutoPlaylistMinAlbumTracks,
      setAppearanceSectionOpen,
      setAutoPlaylistsSectionOpen,
      setNotesSectionOpen,
      setAutoTaggingSectionOpen,
      setBackgroundColor,
      setBackgroundImage,
      setBackgroundImageOpacity,
      setBehaviorSectionOpen,
      setPinnedSectionOpen,
      setLibrarySectionOpen,
      setMediaSectionOpen,
      setAdminSectionOpen,
      setCameraSettingsOpen,
      setFrostDisabledOnMobile,
      setFrostEnabled,
      setFrostStrength,
      setTransparencyEnabled,
      setSurfaceOpacity,
      setThumbnailsEnabled,
      setGridIconSize,
      setListIconSize,
      setSkipDeleteConfirmation,
      setSystemTagsVisible,
      setToastLevel,
      skipDeleteConfirmation,
      syncAppearanceFromServer,
      syncBehaviorFromServer,
      syncFromServer,
      tabIconColor,
      toastLevel,
      updateSettings,
    };
  },
  {
    persist: {
      pick: [
        "accentColor",
        "tabIconColor",
        "backgroundColor",
        "backgroundImageKey",
        "backgroundImageUpdatedAt",
        "backgroundImageOpacity",
        "frostEnabled",
        "frostStrength",
        "frostDisabledOnMobile",
        "transparencyEnabled",
        "surfaceOpacity",
        "thumbnailsEnabled",
        "fontFamily",
        "cornerRadius",
        "gridIconSize",
        "listIconSize",
        "skipDeleteConfirmation",
        "toastLevel",
        "allowAutoTagRegression",
        "allowAutomaticMetadataOverwrite",
        "isAppearanceSectionOpen",
        "isBehaviorSectionOpen",
        "isAutoTaggingSectionOpen",
        "isNotesSectionOpen",
        "isSystemTagsVisible",
        "isPinnedSectionOpen",
        "isLibrarySectionOpen",
        "isMediaSectionOpen",
        "isAdminSectionOpen",
        "isCameraSettingsOpen",
      ],
    },
  },
);

if (import.meta.hot) {
  import.meta.hot.accept(acceptHMRUpdate(useSettingsStore, import.meta.hot));
}
