import type { MoveNames, RenamedItem, TransferResponse } from "@/api/directory";
import type { MoveRecord } from "@/composables/useExplorerDragSession";

import { ORIGINAL_NAME_TAKEN, describeRenamed, quoted } from "@/features/toast/format";

export interface ExplorerMoveDeps {
  moveFiles: (args: {
    fileIds: string[];
    destinationId: string | null;
    originId: string | null;
    names?: MoveNames;
  }) => Promise<TransferResponse>;
  moveDirectories: (args: {
    directoryIds: string[];
    destinationId: string | null;
    originId: string | null;
    names?: MoveNames;
  }) => Promise<TransferResponse>;
}

export interface ExplorerMoveOutcome {
  errors: unknown[];
  /** The items that got another name, because theirs was taken at the destination. */
  renamed: RenamedItem[];
}

interface TransferToast {
  title: string;
  description?: string;
}

/** Files and folders move through separate endpoints, so both run in parallel. */
export const executeExplorerMove = async (
  record: MoveRecord,
  deps: ExplorerMoveDeps,
): Promise<ExplorerMoveOutcome> => {
  const tasks: Promise<TransferResponse>[] = [];
  const { destinationId, names, originId } = record;

  if (record.fileIds.length > 0) {
    tasks.push(deps.moveFiles({ destinationId, fileIds: record.fileIds, names, originId }));
  }

  if (record.directoryIds.length > 0) {
    tasks.push(
      deps.moveDirectories({ destinationId, directoryIds: record.directoryIds, names, originId }),
    );
  }

  const errors: unknown[] = [];
  const renamed: RenamedItem[] = [];

  for (const result of await Promise.allSettled(tasks)) {
    if (result.status === "rejected") errors.push(result.reason);
    else renamed.push(...result.value.renamed);
  }

  return { errors, renamed };
};

/** The move back, which also gives items the names they had before the move. */
export const reverseMove = (record: MoveRecord, renamed: RenamedItem[]): MoveRecord => ({
  ...record,
  destinationId: record.originId,
  destinationName: record.originName,
  names:
    renamed.length > 0
      ? Object.fromEntries(renamed.map(({ id, oldName }) => [id, oldName]))
      : undefined,
  originId: record.destinationId,
  originName: record.destinationName,
});

/** Adds the new names of items whose own was taken to the message about a move or a copy. */
export const describeTransfer = (
  { title, count }: { title: string; count: number },
  renamed: RenamedItem[],
): TransferToast => {
  const [first] = renamed;

  if (!first) return { title };

  if (count === 1) {
    return { description: ORIGINAL_NAME_TAKEN, title: `${title} as ${quoted(first.name)}` };
  }

  return { description: describeRenamed(renamed.length), title };
};

export const describeMove = (record: MoveRecord, renamed: RenamedItem[]): TransferToast => {
  const count = record.fileIds.length + record.directoryIds.length;
  const subject = count === 1 ? quoted(record.leadName) : `${count} items`;

  return describeTransfer(
    { count, title: `Moved ${subject} to ${record.destinationName}` },
    renamed,
  );
};
