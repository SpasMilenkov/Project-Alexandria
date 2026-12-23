import { createPinia, setActivePinia } from "pinia";
import { beforeEach, describe, expect, it } from "vitest";

import { ToastLevel } from "@/enums";
import { useSettingsStore } from "@/stores/settings";

//oxlint-disable-next-line max-lines-per-function, oxlint-disable-next-line max-statements
describe("useSettingsStore", () => {
  beforeEach(() => {
    setActivePinia(createPinia());
  });

  it("starts with default values", () => {
    const store = useSettingsStore();
    expect(store.accentColor).toBe("emerald");
    expect(store.backgroundColor).toBe("cream");
    expect(store.backgroundImage).toBeNull();
    expect(store.backgroundImageKey).toBeNull();
    expect(store.backgroundImageOpacity).toBe(0.35);
    expect(store.frostEnabled).toBe(true);
    expect(store.frostStrength).toBe(8);
    expect(store.frostDisabledOnMobile).toBe(false);
    expect(store.transparencyEnabled).toBe(true);
    expect(store.surfaceOpacity).toBe(60);
    expect(store.thumbnailsEnabled).toBe(true);
    expect(store.gridIconSize).toBe(48);
    expect(store.listIconSize).toBe(20);
    expect(store.skipDeleteConfirmation).toBe(false);
    expect(store.toastLevel).toBe(ToastLevel.All);
    expect(store.isAppearanceSectionOpen).toBe(true);
    expect(store.isBehaviorSectionOpen).toBe(true);
  });

  it("getSettings returns all settings as a flat object", () => {
    const store = useSettingsStore();
    const settings = store.getSettings;
    expect(settings.accentColor).toBe("emerald");
    expect(settings.backgroundColor).toBe("cream");
    expect(settings.gridIconSize).toBe(48);
  });

  describe("accentColor", () => {
    it("setAccentColor updates the value", () => {
      const store = useSettingsStore();
      store.setAccentColor("blue");
      expect(store.accentColor).toBe("blue");
    });
  });

  describe("backgroundColor", () => {
    it("setBackgroundColor updates to a valid preset", () => {
      const store = useSettingsStore();
      store.setBackgroundColor("midnight");
      expect(store.backgroundColor).toBe("midnight");
    });

    it("setBackgroundColor ignores invalid values", () => {
      const store = useSettingsStore();
      store.setBackgroundColor("hot-pink");
      expect(store.backgroundColor).toBe("cream");
    });
  });

  describe("backgroundImage", () => {
    it("setBackgroundImage updates the value", () => {
      const store = useSettingsStore();
      store.setBackgroundImage("url://img.jpg");
      expect(store.backgroundImage).toBe("url://img.jpg");
    });

    it("setBackgroundImage accepts null", () => {
      const store = useSettingsStore();
      store.setBackgroundImage("url://img.jpg");
      store.setBackgroundImage(null);
      expect(store.backgroundImage).toBeNull();
    });

    it("hasBackgroundImage is false when no key is configured", () => {
      const store = useSettingsStore();
      store.setBackgroundImage("url://img.jpg");
      expect(store.hasBackgroundImage).toBe(false);
    });

    it("hasBackgroundImage is true when a key is configured", () => {
      const store = useSettingsStore();
      store.backgroundImageKey = "key-123";
      expect(store.hasBackgroundImage).toBe(true);
    });

    it("clearBackgroundImage resets image fields", () => {
      const store = useSettingsStore();
      store.setBackgroundImage("url://img.jpg");
      store.backgroundImageKey = "key-123";
      store.backgroundImageUpdatedAt = "2024-01-01";
      store.clearBackgroundImage();
      expect(store.backgroundImage).toBeNull();
      expect(store.backgroundImageKey).toBeNull();
      expect(store.backgroundImageUpdatedAt).toBeNull();
    });
  });

  describe("backgroundImageOpacity", () => {
    it("setBackgroundImageOpacity clamps to min 0.1", () => {
      const store = useSettingsStore();
      store.setBackgroundImageOpacity(0);
      expect(store.backgroundImageOpacity).toBe(0.1);
    });

    it("setBackgroundImageOpacity clamps to max 0.65", () => {
      const store = useSettingsStore();
      store.setBackgroundImageOpacity(1);
      expect(store.backgroundImageOpacity).toBe(0.65);
    });

    it("setBackgroundImageOpacity accepts values in range", () => {
      const store = useSettingsStore();
      store.setBackgroundImageOpacity(0.4);
      expect(store.backgroundImageOpacity).toBe(0.4);
    });
  });

  describe("frosted glass", () => {
    it("setFrostEnabled toggles the value", () => {
      const store = useSettingsStore();
      store.setFrostEnabled(false);
      expect(store.frostEnabled).toBe(false);
      store.setFrostEnabled(true);
      expect(store.frostEnabled).toBe(true);
    });

    it("setFrostStrength clamps to min 0", () => {
      const store = useSettingsStore();
      store.setFrostStrength(-5);
      expect(store.frostStrength).toBe(0);
    });

    it("setFrostStrength clamps to max 24", () => {
      const store = useSettingsStore();
      store.setFrostStrength(100);
      expect(store.frostStrength).toBe(24);
    });

    it("setFrostStrength rounds to whole pixels", () => {
      const store = useSettingsStore();
      store.setFrostStrength(12.7);
      expect(store.frostStrength).toBe(13);
    });

    it("setFrostDisabledOnMobile toggles the value", () => {
      const store = useSettingsStore();
      store.setFrostDisabledOnMobile(true);
      expect(store.frostDisabledOnMobile).toBe(true);
    });

    it("updateSettings applies frost fields", () => {
      const store = useSettingsStore();
      store.updateSettings({ frostEnabled: false, frostStrength: 16 });
      expect(store.frostEnabled).toBe(false);
      expect(store.frostStrength).toBe(16);
    });
  });

  describe("surface transparency", () => {
    it("setTransparencyEnabled toggles the value", () => {
      const store = useSettingsStore();
      store.setTransparencyEnabled(false);
      expect(store.transparencyEnabled).toBe(false);
      store.setTransparencyEnabled(true);
      expect(store.transparencyEnabled).toBe(true);
    });

    it("setSurfaceOpacity clamps to min 10", () => {
      const store = useSettingsStore();
      store.setSurfaceOpacity(-5);
      expect(store.surfaceOpacity).toBe(10);
    });

    it("setSurfaceOpacity clamps to max 95", () => {
      const store = useSettingsStore();
      store.setSurfaceOpacity(200);
      expect(store.surfaceOpacity).toBe(95);
    });

    it("setSurfaceOpacity rounds to whole percent", () => {
      const store = useSettingsStore();
      store.setSurfaceOpacity(62.7);
      expect(store.surfaceOpacity).toBe(63);
    });

    it("updateSettings applies transparency fields", () => {
      const store = useSettingsStore();
      store.updateSettings({ transparencyEnabled: false, surfaceOpacity: 80 });
      expect(store.transparencyEnabled).toBe(false);
      expect(store.surfaceOpacity).toBe(80);
    });

    it("getAppearanceSettings maps local names to the server wire shape", () => {
      const store = useSettingsStore();
      store.setFrostEnabled(false);
      store.setFrostStrength(16);
      store.setFrostDisabledOnMobile(true);
      store.setTransparencyEnabled(false);
      store.setSurfaceOpacity(80);
      store.setThumbnailsEnabled(false);
      store.setFontFamily("serif");
      store.setCornerRadius(1);
      const payload = store.getAppearanceSettings;
      expect(payload.backgroundBlurEnabled).toBe(false);
      expect(payload.backgroundBlurAmount).toBe(16);
      expect(payload.disableBlurOnMobile).toBe(true);
      expect(payload.transparencyEnabled).toBe(false);
      expect(payload.surfaceOpacity).toBe(80);
      expect(payload.thumbnailsEnabled).toBe(false);
      expect(payload.fontFamily).toBe("serif");
      expect(payload.cornerRadius).toBe(1);
      expect(payload.accentColor).toBe("emerald");
    });
  });

  describe("interface font and corner radius", () => {
    it("setFontFamily switches between known fonts", () => {
      const store = useSettingsStore();
      store.setFontFamily("mono");
      expect(store.fontFamily).toBe("mono");
      store.setFontFamily("serif");
      expect(store.fontFamily).toBe("serif");
    });

    it("setCornerRadius clamps to the 0 to 1 range", () => {
      const store = useSettingsStore();
      store.setCornerRadius(-2);
      expect(store.cornerRadius).toBe(0);
      store.setCornerRadius(5);
      expect(store.cornerRadius).toBe(1);
      store.setCornerRadius(0.5);
      expect(store.cornerRadius).toBe(0.5);
    });

    it("updateSettings applies fontFamily and cornerRadius", () => {
      const store = useSettingsStore();
      store.updateSettings({ fontFamily: "mono", cornerRadius: 1 });
      expect(store.fontFamily).toBe("mono");
      expect(store.cornerRadius).toBe(1);
    });
  });

  describe("file thumbnails", () => {
    it("setThumbnailsEnabled toggles the value", () => {
      const store = useSettingsStore();
      store.setThumbnailsEnabled(false);
      expect(store.thumbnailsEnabled).toBe(false);
      store.setThumbnailsEnabled(true);
      expect(store.thumbnailsEnabled).toBe(true);
    });

    it("updateSettings applies thumbnailsEnabled", () => {
      const store = useSettingsStore();
      store.updateSettings({ thumbnailsEnabled: false });
      expect(store.thumbnailsEnabled).toBe(false);
    });
  });

  describe("gridIconSize", () => {
    it("setGridIconSize clamps to min 12", () => {
      const store = useSettingsStore();
      store.setGridIconSize(0);
      expect(store.gridIconSize).toBe(12);
    });

    it("setGridIconSize clamps to max 64", () => {
      const store = useSettingsStore();
      store.setGridIconSize(100);
      expect(store.gridIconSize).toBe(64);
    });

    it("setGridIconSize accepts values in range", () => {
      const store = useSettingsStore();
      store.setGridIconSize(32);
      expect(store.gridIconSize).toBe(32);
    });
  });

  describe("listIconSize", () => {
    it("setListIconSize clamps to min 12", () => {
      const store = useSettingsStore();
      store.setListIconSize(0);
      expect(store.listIconSize).toBe(12);
    });

    it("setListIconSize clamps to max 64", () => {
      const store = useSettingsStore();
      store.setListIconSize(100);
      expect(store.listIconSize).toBe(64);
    });
  });

  describe("skipDeleteConfirmation", () => {
    it("setSkipDeleteConfirmation updates the value", () => {
      const store = useSettingsStore();
      store.setSkipDeleteConfirmation(true);
      expect(store.skipDeleteConfirmation).toBe(true);
      store.setSkipDeleteConfirmation(false);
      expect(store.skipDeleteConfirmation).toBe(false);
    });
  });

  describe("toastLevel", () => {
    it("setToastLevel updates the value", () => {
      const store = useSettingsStore();
      store.setToastLevel(ToastLevel.Silent);
      expect(store.toastLevel).toBe(ToastLevel.Silent);
    });
  });

  describe("allowAutomaticMetadataOverwrite", () => {
    it("defaults to false", () => {
      const store = useSettingsStore();
      expect(store.allowAutomaticMetadataOverwrite).toBe(false);
    });

    it("setAllowAutomaticMetadataOverwrite updates the value", () => {
      const store = useSettingsStore();
      store.setAllowAutomaticMetadataOverwrite(true);
      expect(store.allowAutomaticMetadataOverwrite).toBe(true);
      expect(store.getSettings.allowAutomaticMetadataOverwrite).toBe(true);
    });

    it("syncBehaviorFromServer applies the value", () => {
      const store = useSettingsStore();
      store.syncBehaviorFromServer({
        skipDeleteConfirmation: false,
        toastLevel: ToastLevel.All,
        allowAutoTagRegression: false,
        allowAutomaticMetadataOverwrite: true,
        autoPlaylistMinTracks: 10,
        autoPlaylistMinArtistTracks: 2,
        autoPlaylistMinAlbumTracks: 2,
      });
      expect(store.allowAutomaticMetadataOverwrite).toBe(true);
    });

    it("resetSettings restores the default", () => {
      const store = useSettingsStore();
      store.setAllowAutomaticMetadataOverwrite(true);
      store.resetSettings();
      expect(store.allowAutomaticMetadataOverwrite).toBe(false);
    });
  });

  describe("autoPlaylistMinTracks", () => {
    it("defaults to 10", () => {
      const store = useSettingsStore();
      expect(store.autoPlaylistMinTracks).toBe(10);
    });

    it("setAutoPlaylistMinTracks updates the value", () => {
      const store = useSettingsStore();
      store.setAutoPlaylistMinTracks(5);
      expect(store.autoPlaylistMinTracks).toBe(5);
      expect(store.getSettings.autoPlaylistMinTracks).toBe(5);
    });

    it("syncBehaviorFromServer applies the value", () => {
      const store = useSettingsStore();
      store.syncBehaviorFromServer({
        skipDeleteConfirmation: false,
        toastLevel: ToastLevel.All,
        allowAutoTagRegression: false,
        allowAutomaticMetadataOverwrite: false,
        autoPlaylistMinTracks: 3,
        autoPlaylistMinArtistTracks: 4,
        autoPlaylistMinAlbumTracks: 5,
      });
      expect(store.autoPlaylistMinTracks).toBe(3);
      expect(store.autoPlaylistMinArtistTracks).toBe(4);
      expect(store.autoPlaylistMinAlbumTracks).toBe(5);
    });

    it("artist and album minimums default to 2", () => {
      const store = useSettingsStore();
      expect(store.autoPlaylistMinArtistTracks).toBe(2);
      expect(store.autoPlaylistMinAlbumTracks).toBe(2);
      expect(store.isAutoPlaylistsModified).toBe(false);
    });

    it("a changed album minimum marks the section modified", () => {
      const store = useSettingsStore();
      store.setAutoPlaylistMinAlbumTracks(3);
      expect(store.isAutoPlaylistsModified).toBe(true);
    });

    it("resetAutoPlaylistSettings restores the defaults", () => {
      const store = useSettingsStore();
      store.setAutoPlaylistMinTracks(3);
      store.setAutoPlaylistMinArtistTracks(4);
      store.setAutoPlaylistMinAlbumTracks(5);
      store.resetAutoPlaylistSettings();
      expect(store.autoPlaylistMinTracks).toBe(10);
      expect(store.autoPlaylistMinArtistTracks).toBe(2);
      expect(store.autoPlaylistMinAlbumTracks).toBe(2);
    });
  });

  describe("UI section toggles", () => {
    it("setAppearanceSectionOpen updates the value", () => {
      const store = useSettingsStore();
      store.setAppearanceSectionOpen(false);
      expect(store.isAppearanceSectionOpen).toBe(false);
    });

    it("setBehaviorSectionOpen updates the value", () => {
      const store = useSettingsStore();
      store.setBehaviorSectionOpen(false);
      expect(store.isBehaviorSectionOpen).toBe(false);
    });
  });

  describe("getCurrentBackgroundPreset", () => {
    it("returns the matching preset", () => {
      const store = useSettingsStore();
      const preset = store.getCurrentBackgroundPreset;
      expect(preset.name).toBe("cream");
    });

    it("returns the first preset for unknown background", () => {
      const store = useSettingsStore();
      store.backgroundColor = "nonexistent";
      const preset = store.getCurrentBackgroundPreset;
      expect(preset.name).toBe("system");
    });
  });

  describe("syncFromServer", () => {
    it("syncAppearanceFromServer updates appearance fields", () => {
      const store = useSettingsStore();
      store.syncAppearanceFromServer({
        accentColor: "green",
        backgroundBlurAmount: 12,
        backgroundBlurEnabled: false,
        backgroundColor: "ink",
        backgroundImageKey: "img-key",
        backgroundImageOpacity: 0.5,
        backgroundImageUpdatedAt: "2024-06-01",
        cornerRadius: 1,
        disableBlurOnMobile: true,
        fontFamily: "serif",
        gridIconSize: 32,
        listIconSize: 16,
        surfaceOpacity: 80,
        thumbnailsEnabled: false,
        transparencyEnabled: false,
      });
      expect(store.accentColor).toBe("green");
      expect(store.backgroundColor).toBe("ink");
      expect(store.backgroundImageKey).toBe("img-key");
      expect(store.backgroundImageOpacity).toBe(0.5);
      expect(store.gridIconSize).toBe(32);
      expect(store.listIconSize).toBe(16);
      expect(store.frostEnabled).toBe(false);
      expect(store.frostStrength).toBe(12);
      expect(store.frostDisabledOnMobile).toBe(true);
      expect(store.transparencyEnabled).toBe(false);
      expect(store.surfaceOpacity).toBe(80);
      expect(store.thumbnailsEnabled).toBe(false);
      expect(store.fontFamily).toBe("serif");
      expect(store.cornerRadius).toBe(1);
    });

    it("syncBehaviorFromServer updates behavior fields", () => {
      const store = useSettingsStore();
      store.syncBehaviorFromServer({
        skipDeleteConfirmation: true,
        toastLevel: ToastLevel.ErrorsOnly,
        allowAutoTagRegression: false,
        allowAutomaticMetadataOverwrite: false,
        autoPlaylistMinTracks: 10,
        autoPlaylistMinArtistTracks: 2,
        autoPlaylistMinAlbumTracks: 2,
      });
      expect(store.skipDeleteConfirmation).toBe(true);
      expect(store.toastLevel).toBe(ToastLevel.ErrorsOnly);
    });

    it("syncFromServer updates both appearance and behavior", () => {
      const store = useSettingsStore();
      store.syncFromServer(
        {
          accentColor: "red",
          backgroundBlurAmount: 8,
          backgroundBlurEnabled: true,
          backgroundColor: "cool",
          backgroundImageKey: null,
          backgroundImageOpacity: 0.3,
          backgroundImageUpdatedAt: null,
          cornerRadius: 0.25,
          disableBlurOnMobile: false,
          fontFamily: "system",
          gridIconSize: 24,
          listIconSize: 14,
          surfaceOpacity: 60,
          thumbnailsEnabled: true,
          transparencyEnabled: true,
        },
        { skipDeleteConfirmation: true, toastLevel: ToastLevel.Silent },
      );
      expect(store.accentColor).toBe("red");
      expect(store.skipDeleteConfirmation).toBe(true);
    });
  });

  describe("updateSettings", () => {
    it("updates only the provided fields", () => {
      const store = useSettingsStore();
      store.updateSettings({ accentColor: "purple", toastLevel: ToastLevel.ErrorsOnly });
      expect(store.accentColor).toBe("purple");
      expect(store.toastLevel).toBe(ToastLevel.ErrorsOnly);
      expect(store.gridIconSize).toBe(48);
    });

    it("ignores undefined fields", () => {
      const store = useSettingsStore();
      store.updateSettings({});
      expect(store.accentColor).toBe("emerald");
    });
  });

  describe("resetSettings", () => {
    it("resets all settings to defaults", () => {
      const store = useSettingsStore();
      store.setAccentColor("blue");
      store.setBackgroundColor("midnight");
      store.setGridIconSize(64);
      store.setSkipDeleteConfirmation(true);
      store.setFrostEnabled(false);
      store.setFrostStrength(20);
      store.setFrostDisabledOnMobile(true);
      store.setTransparencyEnabled(false);
      store.setSurfaceOpacity(90);
      store.setThumbnailsEnabled(false);
      store.resetSettings();
      expect(store.accentColor).toBe("emerald");
      expect(store.backgroundColor).toBe("cream");
      expect(store.gridIconSize).toBe(48);
      expect(store.skipDeleteConfirmation).toBe(false);
      expect(store.frostEnabled).toBe(true);
      expect(store.frostStrength).toBe(8);
      expect(store.frostDisabledOnMobile).toBe(false);
      expect(store.transparencyEnabled).toBe(true);
      expect(store.surfaceOpacity).toBe(60);
      expect(store.thumbnailsEnabled).toBe(true);
    });

    it("clears the background image and its server metadata", () => {
      const store = useSettingsStore();
      store.setBackgroundImage("url://img.jpg");
      store.backgroundImageKey = "key-123";
      store.backgroundImageUpdatedAt = "2024-01-01";
      store.resetSettings();
      expect(store.backgroundImage).toBeNull();
      expect(store.backgroundImageKey).toBeNull();
      expect(store.backgroundImageUpdatedAt).toBeNull();
      expect(store.isAppearanceModified).toBe(false);
    });
  });

  describe("resetAppearanceSettings", () => {
    it("resets only appearance fields", () => {
      const store = useSettingsStore();
      store.setAccentColor("blue");
      store.setGridIconSize(64);
      store.setSkipDeleteConfirmation(true);
      store.setFrostEnabled(false);
      store.setTransparencyEnabled(false);
      store.setSurfaceOpacity(90);
      store.setThumbnailsEnabled(false);
      store.setFontFamily("mono");
      store.setCornerRadius(1);
      store.resetAppearanceSettings();
      expect(store.accentColor).toBe("emerald");
      expect(store.gridIconSize).toBe(48);
      expect(store.frostEnabled).toBe(true);
      expect(store.frostStrength).toBe(8);
      expect(store.transparencyEnabled).toBe(true);
      expect(store.surfaceOpacity).toBe(60);
      expect(store.thumbnailsEnabled).toBe(true);
      expect(store.fontFamily).toBe("system");
      expect(store.cornerRadius).toBe(0.25);
      expect(store.skipDeleteConfirmation).toBe(true);
    });

    it("clears the background image and its server metadata", () => {
      const store = useSettingsStore();
      store.setBackgroundImage("url://img.jpg");
      store.backgroundImageKey = "key-123";
      store.backgroundImageUpdatedAt = "2024-01-01";
      store.resetAppearanceSettings();
      expect(store.backgroundImage).toBeNull();
      expect(store.backgroundImageKey).toBeNull();
      expect(store.backgroundImageUpdatedAt).toBeNull();
      expect(store.isAppearanceModified).toBe(false);
    });
  });

  describe("resetBehaviorSettings", () => {
    it("resets only behavior fields", () => {
      const store = useSettingsStore();
      store.setSkipDeleteConfirmation(true);
      store.setToastLevel(ToastLevel.Silent);
      store.setAccentColor("blue");
      store.resetBehaviorSettings();
      expect(store.skipDeleteConfirmation).toBe(false);
      expect(store.toastLevel).toBe(ToastLevel.All);
      expect(store.accentColor).toBe("blue");
    });
  });

  describe("resetAutoTaggingSettings", () => {
    it("resets both auto-tagging settings", () => {
      const store = useSettingsStore();
      store.setAllowAutoTagRegression(true);
      store.setAllowAutomaticMetadataOverwrite(true);
      store.resetAutoTaggingSettings();
      expect(store.allowAutoTagRegression).toBe(false);
      expect(store.allowAutomaticMetadataOverwrite).toBe(false);
      expect(store.isAutoTaggingModified).toBe(false);
    });
  });

  describe("tabIconColor", () => {
    it("matches the accent by default", () => {
      const store = useSettingsStore();
      expect(store.tabIconColor).toBe("accent");
      expect(store.getAppearanceSettings.tabIconColor).toBe("accent");
    });

    it("accepts palette colors and falls back to the accent for anything else", () => {
      const store = useSettingsStore();

      store.setTabIconColor("sky");
      expect(store.tabIconColor).toBe("sky");
      expect(store.isAppearanceModified).toBe(true);

      store.setTabIconColor("chartreuse" as never);
      expect(store.tabIconColor).toBe("accent");

      store.setTabIconColor("sky");
      store.setTabIconColor(undefined);
      expect(store.tabIconColor).toBe("accent");
    });

    it("hydrates from a server payload that predates the field", () => {
      const store = useSettingsStore();
      store.setTabIconColor("rose");

      const { tabIconColor: _omitted, ...legacy } = store.getAppearanceSettings;
      store.syncAppearanceFromServer(legacy as never);

      expect(store.tabIconColor).toBe("accent");
    });

    it("resets with the rest of appearance", () => {
      const store = useSettingsStore();
      store.setTabIconColor("violet");
      store.resetAppearanceSettings();
      expect(store.tabIconColor).toBe("accent");
    });
  });

  describe("resetUIState", () => {
    it("resets UI section toggles", () => {
      const store = useSettingsStore();
      store.setAppearanceSectionOpen(false);
      store.setBehaviorSectionOpen(false);
      store.resetUIState();
      expect(store.isAppearanceSectionOpen).toBe(true);
      expect(store.isBehaviorSectionOpen).toBe(true);
    });
  });
});
