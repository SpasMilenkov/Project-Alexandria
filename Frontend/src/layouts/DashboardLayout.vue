<template>
  <UDashboardGroup storage-key="alexandria-sidebar" unit="rem">
    <UDashboardSidebar
      v-model:collapsed="isCollapsed"
      collapsible
      resizable
      :min-size="13"
      :max-size="20"
      :default-size="14"
      :collapsed-size="4"
      :ui="sidebarUi"
      mode="modal"
      toggle-side="right"
    >
      <template #header="{ collapsed }">
        <LogoComponent v-if="!collapsed" class="h-5 w-auto shrink-0" />
        <UDashboardSidebarCollapse :class="collapsed ? 'mx-auto' : 'ms-auto'" />
      </template>

      <template #default="{ collapsed }">
        <div class="hidden lg:flex lg:flex-col lg:flex-1 gap-1 min-w-0 overflow-x-hidden">
          <SidebarPinned
            v-if="hasPins"
            :items="pinnedPages"
            :collapsed="collapsed"
            :open="settingsStore.isPinnedSectionOpen"
            @update:open="settingsStore.setPinnedSectionOpen"
            @unpin="unpinPage"
            @reorder="reorder"
          />

          <SidebarSection
            v-for="(section, index) in sidebarSections"
            :key="section.id"
            :section="section"
            :collapsed="collapsed"
            :separated="hasPins || index > 0"
            :open="isSectionOpen(section.id)"
            @update:open="(value) => setSectionOpen(section.id, value)"
            @pin="pinPage"
          />
        </div>

        <div class="flex flex-col flex-1 min-w-0 lg:hidden overflow-y-auto overflow-x-hidden">
          <template v-if="hasPins">
            <div class="px-3 pt-6 pb-1">
              <p class="text-[10px] font-semibold uppercase tracking-widest text-dimmed px-2 mb-1">
                Pinned
              </p>
            </div>

            <nav class="flex flex-col gap-0.5 px-3" aria-label="Pinned pages">
              <MobileNavItem
                v-for="item in pinnedPages"
                :key="item.to"
                :icon="item.icon"
                :label="item.label"
                :to="item.to"
                :active="isSidebarItemActive(item, route.name)"
              />
            </nav>
          </template>

          <template v-for="section in sidebarSections" :key="section.id">
            <div v-if="section.id !== 'library' || hasPins" class="px-3 pt-6 pb-1">
              <p class="text-[10px] font-semibold uppercase tracking-widest text-dimmed px-2 mb-1">
                {{ section.label }}
              </p>
            </div>

            <nav
              class="flex flex-col gap-0.5 px-3"
              :class="{ 'pt-5': section.id === 'library' && !hasPins }"
              :aria-label="`${section.label} navigation`"
            >
              <MobileNavItem
                v-for="item in section.items"
                :key="item.to"
                :icon="item.icon"
                :label="item.label"
                :to="item.to"
                :active="isSidebarItemActive(item, route.name)"
              />
            </nav>
          </template>

          <div class="px-3 pt-6 pb-1">
            <p class="text-[10px] font-semibold uppercase tracking-widest text-dimmed px-2 mb-1">
              Account
            </p>
          </div>
          <nav class="flex flex-col gap-0.5 px-3 pb-3 min-w-0" aria-label="Account navigation">
            <MobileNavItem
              v-for="item in mobileAccountItems"
              :key="item.label"
              :icon="item.icon"
              :label="item.label"
              :to="item.to"
              :action="item.action"
            />
          </nav>
        </div>
      </template>

      <template #footer="{ collapsed }">
        <div class="hidden w-full min-w-0 lg:block">
          <SidebarUserMenu
            :collapsed="collapsed"
            @logout="handleLogout"
            @report-problem="openReportProblemModal"
          />
        </div>

        <UButton
          label="Log out"
          icon="i-lucide-log-out"
          color="neutral"
          variant="link"
          size="sm"
          block
          class="justify-start text-gray-600 dark:text-gray-400 hover:text-gray-900 dark:hover:text-gray-100 lg:hidden"
          @click="handleLogout"
        />
      </template>
    </UDashboardSidebar>

    <UDashboardPanel :ui="{ body: 'sm:p-0 p-0 gap-0 overflow-hidden' }">
      <template #header>
        <UDashboardNavbar toggle-side="right" :ui="navbarUi">
          <template #left>
            <UButton
              v-if="player.playerDismissed && player.hasActiveFile && player.isAudio"
              label="Resume music"
              icon="i-lucide-music"
              color="primary"
              variant="soft"
              size="sm"
              @click="player.resumePlayer()"
            />
            <MobilePlayerIsland
              v-if="
                MobilePlayerIsland &&
                isMobile &&
                streamingEnabled &&
                player.isAudio &&
                player.hasActiveFile &&
                !player.playerDismissed
              "
            />
          </template>
          <template #right>
            <div id="dashboard-navbar-actions" class="flex items-center gap-2 empty:hidden" />

            <UTooltip text="Show app shortcuts">
              <UButton
                class="md:block hidden"
                icon="i-lucide-keyboard"
                size="xl"
                variant="ghost"
                color="neutral"
                @click="openShortCutsModal"
              />
            </UTooltip>
            <UTooltip text="Toggle light and dark mode">
              <UColorModeButton />
            </UTooltip>
          </template>
        </UDashboardNavbar>
      </template>

      <template #body>
        <div class="flex flex-col flex-1 min-h-0 min-w-0">
          <div class="flex min-h-0 flex-1 flex-row min-w-0 overflow-hidden">
            <div class="flex-1 min-w-0 overflow-y-auto h-full">
              <slot />
            </div>
            <div v-if="lyricsEnabled" class="hidden md:contents">
              <LyricsPanel v-model:open="player.lyricsOpen" />
            </div>
          </div>

          <template v-if="streamingEnabled">
            <component :is="AudioEngineHost" v-if="AudioEngineHost" />
            <component
              :is="AudioSkin"
              class="shrink-0"
              v-if="
                AudioSkin &&
                !isMobile &&
                player.isAudio &&
                player.hasActiveFile &&
                !player.playerDismissed
              "
              :style="{ visibility: player.hasActiveFile ? 'visible' : 'hidden' }"
            />
          </template>
        </div>
      </template>
    </UDashboardPanel>
  </UDashboardGroup>
</template>

<script setup lang="ts">
import { useMediaQuery } from "@vueuse/core";
import { computed, defineAsyncComponent, ref } from "vue";
import { useRoute } from "vue-router";

import MobileNavItem from "@/components/dashboard/MobileNavItem.vue";
import SidebarPinned from "@/components/dashboard/SidebarPinned.vue";
import SidebarSection from "@/components/dashboard/SidebarSection.vue";
import SidebarUserMenu from "@/components/dashboard/SidebarUserMenu.vue";
import KeyboardShortcutsModal from "@/components/modals/KeyboardShortcutsModal.vue";
import ReportProblemModal from "@/components/modals/ReportProblemModal.vue";
import LyricsPanel from "@/components/streaming/player/lyrics/LyricsPanel.vue";
import { useAppChrome } from "@/composables/useAppChrome";
import { useOnboardingGuard } from "@/composables/useOnboardingGuard";
import { useSettingsSync } from "@/composables/useSettingsSync";
import { useSidebarPins } from "@/composables/useSidebarPins";
import { useStreamingMediaContext } from "@/composables/useStreamingMediaContext";
import { OnboardingStep } from "@/enums";
import {
  type SidebarSectionId,
  buildSidebarSections,
  isSidebarItemActive,
} from "@/features/navigation/sidebar";
import router from "@/router";
import { useAuthStore } from "@/stores/auth";
import { useSettingsStore } from "@/stores/settings";
import { usePlayerStore } from "@/stores/stream-player";

const streamingEnabled = import.meta.env.VITE_STREAMING_ENABLED === "true";
const lyricsEnabled = import.meta.env.VITE_LYRICS_ENABLED === "true";

// Add after the existing composable calls (useSettingsSync, useOnboardingGuard)
// The guard matches the streamingEnabled flag already used in the template.
if (streamingEnabled) {
  useStreamingMediaContext();
}

const AudioSkin = streamingEnabled
  ? defineAsyncComponent(() => import("@/components/streaming/player/AudioPlayerSkin.vue"))
  : null;
const AudioEngineHost = streamingEnabled
  ? defineAsyncComponent(() => import("@/components/streaming/player/AudioEngineHost.vue"))
  : null;
const MobilePlayerIsland = streamingEnabled
  ? defineAsyncComponent(() => import("@/components/streaming/player/MobilePlayerIsland.vue"))
  : null;

const player = usePlayerStore();

// Only the surface for this screen size is mounted. A hidden one would keep its panes alive,
// and the island's lyrics pane polls for every track.
const isMobile = useMediaQuery("(max-width: 767px)");

useSettingsSync();
useOnboardingGuard(OnboardingStep.Done);

const authStore = useAuthStore();
const settingsStore = useSettingsStore();
const route = useRoute();

const isCollapsed = ref(false);

// A page can ask for the navigation to step aside, as the note editor's zen mode does. The
// sidebar and its resize handle only show on desktop anyway. The navbar stays on phones,
// because it carries the player island and the menu button there. Both stay mounted, so the
// sidebar keeps its width and section state for when they come back.
const { isHidden: isChromeHidden } = useAppChrome();

const SIDEBAR_ROOT =
  "frosted-glass glass-surface transition-[width] duration-200 ease-out motion-reduce:transition-none data-[dragging=true]:transition-none";
const NAVBAR_ROOT = "glass-surface frosted-glass";

const sidebarUi = computed(() => {
  if (isChromeHidden.value) {
    return {
      footer: "border-t border-default py-2",
      handle: "lg:hidden",
      root: `${SIDEBAR_ROOT} lg:hidden`,
    };
  }

  return { footer: "border-t border-default py-2", root: SIDEBAR_ROOT };
});

const navbarUi = computed(() => {
  if (isChromeHidden.value) return { left: "flex-1 min-w-0", root: `${NAVBAR_ROOT} md:hidden` };

  return { left: "flex-1 min-w-0", root: NAVBAR_ROOT };
});

const overlay = useOverlay();
const shortcutsModal = overlay.create(KeyboardShortcutsModal);

const openShortCutsModal = async () => {
  const instance = shortcutsModal.open();
  await instance.result;
};

const reportProblemModal = overlay.create(ReportProblemModal);

const openReportProblemModal = async () => {
  const instance = reportProblemModal.open();
  await instance.result;
};

defineShortcuts({
  meta_k: openShortCutsModal,
});

const allSections = computed(() =>
  buildSidebarSections({ isAdmin: authStore.isAdmin, streamingEnabled }),
);

const {
  pin,
  pinned: pinnedPages,
  reorder,
  sections: sidebarSections,
  unpin,
} = useSidebarPins(allSections);

const hasPins = computed(() => pinnedPages.value.length > 0);

const isSectionOpen = (id: SidebarSectionId) => {
  if (id === "media") return settingsStore.isMediaSectionOpen;
  if (id === "admin") return settingsStore.isAdminSectionOpen;

  return settingsStore.isLibrarySectionOpen;
};

const setSectionOpen = (id: SidebarSectionId, value: boolean) => {
  if (id === "library") settingsStore.setLibrarySectionOpen(value);
  if (id === "media") settingsStore.setMediaSectionOpen(value);
  if (id === "admin") settingsStore.setAdminSectionOpen(value);
};

// A page that moves into a closed section would seem to disappear.
const pinPage = (to: string) => {
  settingsStore.setPinnedSectionOpen(true);
  void pin(to);
};

const unpinPage = (to: string) => {
  const section = allSections.value.find(({ items }) => items.some((item) => item.to === to));

  if (section) setSectionOpen(section.id, true);
  void unpin(to);
};

interface MobileAccountItem {
  icon: string;
  label: string;
  to?: string;
  action?: () => void;
}

const mobileAccountItems: MobileAccountItem[] = [
  { icon: "i-lucide-user-round", label: "My account", to: "/account" },
  { icon: "i-lucide-settings", label: "Settings", to: "/settings" },
  { icon: "i-lucide-hard-drive", label: "My storage", to: "/my-storage" },
  {
    icon: "i-lucide-life-buoy",
    label: "Report a problem",
    action: () => {
      void openReportProblemModal();
    },
  },
];

const handleLogout = async () => {
  const logout = authStore.logout();

  await router.push("/auth");
  await logout;
};
</script>
