// @vitest-environment happy-dom
import { describe, expect, it, vi } from "vitest";
import { installPageRestore } from "../src/patch/page-restore";

const DOC = "Umb.Collection.Document";
const PAGE_KEY = `listNavigator:page:${DOC}:p1`;

function memoryStorage(values: Record<string, string> = {}): Storage {
  const m = new Map(Object.entries(values));
  return {
    get length() { return m.size; },
    clear: () => m.clear(),
    getItem: (k) => (m.has(k) ? m.get(k)! : null),
    key: (i) => [...m.keys()][i] ?? null,
    removeItem: (k) => void m.delete(k),
    setItem: (k, v) => void m.set(k, String(v)),
  };
}

function state<T>(initial: T) {
  let value = initial;
  const subs = new Set<(v: T) => void>();
  return {
    get value() { return value; },
    set(v: T) { value = v; subs.forEach((s) => s(v)); },
    subscribe(cb: (v: T) => void) { subs.add(cb); cb(value); return { unsubscribe: () => void subs.delete(cb) }; },
  };
}

/** A collection context after Umbraco's initial load: `current` of `total` pages. */
function context(current: number, total: number) {
  const currentPage = state(current);
  const totalPages = state(total);
  const ctx = {
    manifest: { alias: DOC },
    pagination: {
      currentPage,
      totalPages,
      setCurrentPageNumber: vi.fn((n: number) => currentPage.set(Math.min(Math.max(n, 1), totalPages.value))),
      setPageSize: vi.fn(),
      getPageSize: () => 50,
    },
    totalItems: state(total * 50),
    items: state<unknown[]>([]),
    filter: state({}),
    updateFilter: vi.fn(),
    setFilter: vi.fn(),
  };
  return ctx;
}

describe("installPageRestore", () => {
  it("page_restore_restores_after_reload", () => {
    const storage = memoryStorage({ [PAGE_KEY]: "120" });
    const ctx = context(1, 200);

    installPageRestore(ctx, storage, "p1");

    expect(ctx.pagination.setCurrentPageNumber).toHaveBeenCalledTimes(1);
    expect(ctx.pagination.setCurrentPageNumber).toHaveBeenCalledWith(120);
    expect(storage.getItem(PAGE_KEY)).toBe("120");
  });

  it("page_restore_does_not_override_umbraco_restore", () => {
    const storage = memoryStorage({ [PAGE_KEY]: "120" });
    const ctx = context(3, 200); // Umbraco's own page memory already brought the list to page 3

    installPageRestore(ctx, storage, "p1");

    expect(ctx.pagination.setCurrentPageNumber).not.toHaveBeenCalled();
    expect(storage.getItem(PAGE_KEY)).toBe("3");
  });

  it("page_restore_clamps", () => {
    const storage = memoryStorage({ [PAGE_KEY]: "865" });
    const ctx = context(1, 400);

    installPageRestore(ctx, storage, "p1");

    expect(ctx.pagination.setCurrentPageNumber).toHaveBeenCalledWith(400);
  });

  it("page_restore_writes_every_page_change", () => {
    const storage = memoryStorage();
    const ctx = context(1, 200);

    installPageRestore(ctx, storage, "p1");
    ctx.pagination.currentPage.set(7);
    ctx.pagination.currentPage.set(8);

    expect(storage.getItem(PAGE_KEY)).toBe("8");
  });

  it("page_restore_uses_root_without_parent", () => {
    const storage = memoryStorage({ [`listNavigator:page:${DOC}:root`]: "4" });
    const ctx = context(1, 10);

    installPageRestore(ctx, storage, null);

    expect(ctx.pagination.setCurrentPageNumber).toHaveBeenCalledWith(4);
  });

  it("page_restore_runs_once_per_context", () => {
    const storage = memoryStorage({ [PAGE_KEY]: "5" });
    const ctx = context(1, 10);

    installPageRestore(ctx, storage, "p1");
    ctx.pagination.currentPage.set(1);
    ctx.pagination.totalPages.set(12);
    installPageRestore(ctx, storage, "p1"); // a second bar for the same list

    expect(ctx.pagination.setCurrentPageNumber).toHaveBeenCalledTimes(1);
    expect(storage.getItem(PAGE_KEY)).toBe("1");
  });

  it("page_restore_does_nothing_without_an_alias", () => {
    const storage = memoryStorage({ [PAGE_KEY]: "5" });
    const ctx = { ...context(1, 10), manifest: undefined };

    installPageRestore(ctx, storage, "p1");

    expect(ctx.pagination.setCurrentPageNumber).not.toHaveBeenCalled();
    expect(storage.getItem(PAGE_KEY)).toBe("5");
  });
});
