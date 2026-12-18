import type { CollectionContextLike } from "../core/shape.js";
import { pageKey, readPage, writePage } from "../core/storage.js";

const installed = new WeakSet<object>();

function currentValue(source: { subscribe(cb: (value: number) => void): { unsubscribe(): void } }): number {
  let value = 1;
  source.subscribe((v) => (value = v ?? 1)).unsubscribe();
  return value;
}

/**
 * Keeps the list's page in `storage` (sessionStorage) so it survives a reload (spec §4.4). Called by the bar,
 * which exists only after Umbraco's initial load. Once per collection context:
 * - on the first `totalPages` value, goes to the stored page (clamped), unless Umbraco itself restored a page,
 *   which shows as a current page above 1;
 * - from then on, writes every page change.
 */
export function installPageRestore(ctx: CollectionContextLike, storage: Storage, parentUnique: string | null): void {
  if (installed.has(ctx)) return;
  const alias = ctx.manifest?.alias;
  if (!alias) return;
  installed.add(ctx);

  const key = pageKey(alias, parentUnique);
  const pagination = ctx.pagination;
  let decided = false;
  let subscription: { unsubscribe(): void } | undefined;

  subscription = pagination.totalPages.subscribe((totalPages) => {
    if (decided) return;
    decided = true;
    subscription?.unsubscribe();

    if (currentValue(pagination.currentPage) <= 1) {
      const stored = readPage(storage, key, totalPages ?? 1);
      if (stored !== undefined && stored > 1) pagination.setCurrentPageNumber(stored);
    }
    pagination.currentPage.subscribe((page) => {
      if (typeof page === "number" && page >= 1) writePage(storage, key, page);
    });
  });
  if (decided) subscription.unsubscribe();
}
