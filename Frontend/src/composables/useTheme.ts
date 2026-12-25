import { useDark, useMediaQuery } from "@vueuse/core";
import { watchEffect } from "vue";

import { useAppChrome } from "@/composables/useAppChrome";
import {
  AVAILABLE_BACKGROUNDS,
  AVAILABLE_COLORS,
  resolveFontStack,
  useSettingsStore,
} from "@/stores/settings";
import { parseHex } from "@/utils/color";
import { clamp } from "@/utils/math";

/** Convert a 6-digit hex color string to "r,g,b" */
const hexToRgbChannels = (hex: string): string => parseHex(hex).join(",");

export const resolveAccentRGB = (colorName: string): string => {
  const match = AVAILABLE_COLORS.find((c) => c.name === colorName);
  const fallback = AVAILABLE_COLORS.find((c) => c.name === "amber")!;
  return match?.value ?? fallback.value;
};

/**
 * Call once at app root (e.g. app.vue or a layout).
 *
 * Uses VueUse's `useDark` as a first-class reactive source so that every
 * theme-affecting value — isDark, accentColor, backgroundColor,
 * backgroundImage, backgroundImageOpacity — is tracked inside a single
 * `watchEffect`. The effect re-runs synchronously whenever any of them
 * change, with no DOM sniffing or manual watcher wiring needed.
 */

const resolvePreset = (name: string) =>
  AVAILABLE_BACKGROUNDS.find((b) => b.name === name) ?? AVAILABLE_BACKGROUNDS[0];

const applyImageBackground = (
  preset: (typeof AVAILABLE_BACKGROUNDS)[0],
  opts: {
    image: string;
    opacity: number;
    isDark: boolean;
  },
) => {
  const alpha = clamp(opts.opacity, 0.1, 0.65);
  const overlayAlpha = parseFloat((1 - alpha).toFixed(2));
  const overlayHex = opts.isDark ? preset.darkValue || "#09090b" : preset.lightValue || "#ffffff";
  const overlay = `rgba(${hexToRgbChannels(overlayHex)},${overlayAlpha})`;

  Object.assign(document.body.style, {
    backgroundAttachment: "fixed",
    backgroundImage: `linear-gradient(${overlay}, ${overlay}), url(${opts.image})`,
    backgroundPosition: "center",
    backgroundRepeat: "no-repeat",
    backgroundSize: "cover",
  });

  document.body.style.removeProperty("background-color");
  document.documentElement.style.removeProperty("--ui-bg");
};

const applyFlatBackground = (preset: (typeof AVAILABLE_BACKGROUNDS)[0], isDark: boolean) => {
  Object.assign(document.body.style, {
    backgroundAttachment: "",
    backgroundImage: "",
    backgroundPosition: "",
    backgroundRepeat: "",
    backgroundSize: "",
  });

  if (preset.name === "system" || !preset.lightValue) {
    document.body.style.removeProperty("background-color");
    document.documentElement.style.removeProperty("--ui-bg");
    return;
  }

  const bgColor = isDark ? preset.darkValue : preset.lightValue;
  document.body.style.backgroundColor = bgColor;
  document.documentElement.style.setProperty("--ui-bg", bgColor);
};

export const useTheme = () => {
  const store = useSettingsStore();
  const isDark = useDark();
  const isMobile = useMediaQuery("(max-width: 767px)");
  const { isHidden: isChromeHidden } = useAppChrome();

  watchEffect(() => {
    if (typeof document === "undefined") return;

    document.documentElement.style.setProperty(
      "--ui-primary",
      `rgb(${resolveAccentRGB(store.accentColor)})`,
    );

    document.documentElement.style.setProperty("--ui-radius", `${store.cornerRadius}rem`);

    const fontStack = resolveFontStack(store.fontFamily);
    document.documentElement.style.setProperty("--font-sans", fontStack);
    document.documentElement.style.setProperty("--default-font-family", fontStack);

    const preset = resolvePreset(store.backgroundColor);

    // A page that asks the app to step aside, like zen mode in the note editor, gets the plain
    // background colour. The picture stays loaded, so it comes back at once.
    if (store.backgroundImage && !isChromeHidden.value) {
      applyImageBackground(preset, {
        image: store.backgroundImage,
        isDark: isDark.value,
        opacity: store.backgroundImageOpacity,
      });
    } else {
      applyFlatBackground(preset, isDark.value);
    }

    document.documentElement.style.setProperty("--frost-blur", `${store.frostStrength}px`);
    document.documentElement.style.setProperty("--glass-opacity", `${store.surfaceOpacity / 100}`);
    document.documentElement.classList.toggle("frost-off", !store.frostEnabled);
    document.documentElement.classList.toggle("transparency-off", !store.transparencyEnabled);
    document.documentElement.classList.toggle(
      "frost-off-mobile",
      store.frostDisabledOnMobile && isMobile.value,
    );
  });

  return { isDark, isMobile };
};
