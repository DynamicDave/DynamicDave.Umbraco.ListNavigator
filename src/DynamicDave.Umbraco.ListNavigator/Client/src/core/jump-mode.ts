import { supportsJumpBar, type ListKind } from "./list-kind.js";
import type { JumpDocumentData, JumpMediaData } from "../api/types.gen.js";

export type JumpMode = "letters" | "months";

export const LETTERS: readonly string[] = ["#", ..."ABCDEFGHIJKLMNOPQRSTUVWXYZ"];

export interface JumpFilter {
  orderBy?: string;
  orderDirection?: string;
  orderCulture?: string;
  filter?: string;
  dataTypeId?: string;
}

export type JumpTarget = { letter: string } | { year: number; month: number };

/** Letters for name-sorted lists, months for date-sorted lists, null when there is no jump bar. */
export function jumpMode(kind: ListKind, orderBy: string | undefined): JumpMode | null {
  if (!supportsJumpBar(kind)) return null;
  if (orderBy === "name") return "letters";
  if (orderBy === "createDate" || orderBy === "updateDate") return "months";
  return null;
}

function direction(value: string | undefined): "Ascending" | "Descending" | undefined {
  if (!value) return undefined;
  const v = value.toLowerCase();
  if (v.startsWith("desc")) return "Descending";
  if (v.startsWith("asc")) return "Ascending";
  return undefined;
}

function compact<T extends Record<string, unknown>>(bag: T): T {
  for (const key of Object.keys(bag)) {
    if (bag[key] === undefined || bag[key] === "") delete bag[key];
  }
  return bag;
}

export type DocumentJumpArgs = { kind: "content"; path: { parentKey: string }; query: NonNullable<JumpDocumentData["query"]> };
export type MediaJumpArgs = { kind: "media"; path?: undefined; query: NonNullable<JumpMediaData["query"]> };

/**
 * The arguments for the SDK's jump call (`jumpDocument` / `jumpMedia`), also usable for the bounds calls
 * (drop `pageSize` and the target). The current filter, order and culture are passed on so a jump counts
 * inside the list the editor is looking at. A document list needs a parent; media may be at the root.
 */
export function buildJumpQuery(
  kind: "content",
  filter: JumpFilter,
  parentUnique: string | null,
  pageSize: number,
  target: JumpTarget,
): Omit<DocumentJumpArgs, "kind">;
export function buildJumpQuery(
  kind: "media",
  filter: JumpFilter,
  parentUnique: string | null,
  pageSize: number,
  target: JumpTarget,
): Omit<MediaJumpArgs, "kind">;
export function buildJumpQuery(
  kind: ListKind,
  filter: JumpFilter,
  parentUnique: string | null,
  pageSize: number,
  target: JumpTarget,
): Omit<DocumentJumpArgs, "kind"> | Omit<MediaJumpArgs, "kind">;
export function buildJumpQuery(
  kind: ListKind,
  filter: JumpFilter,
  parentUnique: string | null,
  pageSize: number,
  target: JumpTarget,
): Omit<DocumentJumpArgs, "kind"> | Omit<MediaJumpArgs, "kind"> {
  const common = {
    orderBy: filter.orderBy,
    orderDirection: direction(filter.orderDirection),
    filter: filter.filter,
    dataTypeId: filter.dataTypeId,
    pageSize,
    ...("letter" in target ? { letter: target.letter } : { year: target.year, month: target.month }),
  };
  if (kind === "media") {
    return { query: compact({ parentKey: parentUnique ?? undefined, ...common }) };
  }
  return {
    path: { parentKey: parentUnique as string },
    // Umbraco's document collection data source sends `filter.orderCulture ?? "en-US"`; so does the jump.
    query: compact({ ...common, orderCulture: filter.orderCulture ?? "en-US" }),
  };
}

/** The years from the first to the last item (ascending); empty when either end is unknown. */
export function yearsBetween(first: string | null, last: string | null): number[] {
  if (!first || !last) return [];
  const a = new Date(first).getUTCFullYear();
  const b = new Date(last).getUTCFullYear();
  if (!Number.isFinite(a) || !Number.isFinite(b)) return [];
  const from = Math.max(1, Math.min(a, b));
  const to = Math.min(9998, Math.max(a, b));
  const years: number[] = [];
  for (let y = from; y <= to; y++) years.push(y);
  return years;
}
