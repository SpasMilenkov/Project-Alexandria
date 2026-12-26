import { defineMutation, useMutation, useQueryCache } from "@pinia/colada";

import type { PinEdit } from "@/features/navigation/sidebar-pins";

import {
  type AppearanceSettings,
  type BehaviorSettings,
  type NotesSettings,
  type SidebarSettings,
  settingsApi,
} from "@/api/settings";
import { SETTINGS_QUERY_KEYS } from "@/queries/settings";
import { useAuthStore } from "@/stores/auth";
import { useSettingsStore } from "@/stores/settings";

interface OwnerContext {
  ownerId: string | null;
}

const useOwnerGuard = () => {
  const authStore = useAuthStore();
  const currentId = () => authStore.user?.user.id ?? null;

  return {
    capture: (): OwnerContext => ({ ownerId: currentId() }),
    isSameOwner: (ctx?: Partial<OwnerContext>): boolean =>
      Boolean(ctx?.ownerId) && currentId() === ctx?.ownerId,
  };
};

export const updateAppearance = defineMutation(() => {
  const queryCache = useQueryCache();
  const settingsStore = useSettingsStore();
  const { capture, isSameOwner } = useOwnerGuard();

  return useMutation({
    mutation: (data: AppearanceSettings): Promise<AppearanceSettings> =>
      settingsApi.updateAppearance(data),
    onMutate: capture,
    onSuccess(data: AppearanceSettings, _vars: AppearanceSettings, ctx: OwnerContext): void {
      if (!isSameOwner(ctx)) return;

      queryCache.setQueryData(SETTINGS_QUERY_KEYS.appearance(), data);

      // Only take what the server owns. The rest of the store already holds
      // the user's latest edits, and a full sync from a slower response
      // would roll them back.
      settingsStore.backgroundImageKey = data.backgroundImageKey;
      settingsStore.backgroundImageUpdatedAt = data.backgroundImageUpdatedAt;
    },
    onError(_err: Error, _vars: AppearanceSettings, ctx: Partial<OwnerContext>): void {
      if (isSameOwner(ctx)) {
        queryCache.invalidateQueries({ key: SETTINGS_QUERY_KEYS.appearance() });
      }
    },
  });
});

export const updateBehavior = defineMutation(() => {
  const queryCache = useQueryCache();
  const { capture, isSameOwner } = useOwnerGuard();

  return useMutation({
    mutation: (data: BehaviorSettings): Promise<BehaviorSettings> =>
      settingsApi.updateBehavior(data),
    onMutate: capture,
    onSuccess(data: BehaviorSettings, _vars: BehaviorSettings, ctx: OwnerContext): void {
      if (isSameOwner(ctx)) {
        queryCache.setQueryData(SETTINGS_QUERY_KEYS.behavior(), data);
      }
    },
    onError(_err: Error, _vars: BehaviorSettings, ctx: Partial<OwnerContext>): void {
      if (isSameOwner(ctx)) {
        queryCache.invalidateQueries({ key: SETTINGS_QUERY_KEYS.behavior() });
      }
    },
  });
});

// The server refuses a folder that isn't the user's or is in the trash (404).
export const updateNotesSettings = defineMutation(() => {
  const queryCache = useQueryCache();
  const { capture, isSameOwner } = useOwnerGuard();

  return useMutation({
    mutation: (data: NotesSettings): Promise<NotesSettings> => settingsApi.updateNotes(data),
    onMutate: capture,
    onSuccess(data: NotesSettings, _vars: NotesSettings, ctx: OwnerContext): void {
      if (isSameOwner(ctx)) {
        queryCache.setQueryData(SETTINGS_QUERY_KEYS.notes(), data);
      }
    },
    onError(_err: Error, _vars: NotesSettings, ctx: Partial<OwnerContext>): void {
      if (isSameOwner(ctx)) {
        queryCache.invalidateQueries({ key: SETTINGS_QUERY_KEYS.notes() });
      }
    },
  });
});

export const updatePinnedPages = defineMutation(() => {
  const queryCache = useQueryCache();
  const { capture, isSameOwner } = useOwnerGuard();
  let lastSave: Promise<unknown> = Promise.resolve();

  // The edit goes on top of the server's list as it is now, so it doesn't undo what another tab or
  // device changed since this one loaded it.
  const save = async (edit: PinEdit, owner: OwnerContext): Promise<SidebarSettings> => {
    const checkOwner = () => {
      if (!isSameOwner(owner)) throw new Error("The account changed before the pins were saved");
    };

    checkOwner();
    const { pinnedPages } = await settingsApi.getSidebar();
    checkOwner();

    return settingsApi.updateSidebar({ pinnedPages: edit(pinnedPages) });
  };

  return useMutation({
    // One at a time, because two saves side by side would both start from the same list.
    mutation: (edit: PinEdit, owner: OwnerContext): Promise<SidebarSettings> => {
      const result = Promise.allSettled([lastSave]).then(() => save(edit, owner));
      lastSave = result;

      return result;
    },
    onMutate: capture,
    onSuccess(data: SidebarSettings, _vars: PinEdit, ctx: OwnerContext): void {
      if (!isSameOwner(ctx)) return;

      // A load that started before the save would bring the old list back when it finishes.
      queryCache.cancelQueries({ key: SETTINGS_QUERY_KEYS.sidebar() });
      queryCache.setQueryData(SETTINGS_QUERY_KEYS.sidebar(), data);
    },
    onError(_err: Error, _vars: PinEdit, ctx: Partial<OwnerContext>): void {
      if (isSameOwner(ctx)) {
        queryCache.invalidateQueries({ key: SETTINGS_QUERY_KEYS.sidebar() });
      }
    },
  });
});
