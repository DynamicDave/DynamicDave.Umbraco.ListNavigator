import type { Observable } from "@umbraco-cms/backoffice/external/rxjs";

/** The part of Umbraco's collection context (UmbDefaultCollectionContext) that List Navigator uses. */
export interface CollectionContextLike {
  pagination: {
    currentPage: Observable<number>;
    totalPages: Observable<number>;
    setCurrentPageNumber(pageNumber: number): void;
    setPageSize(pageSize: number): void;
    getPageSize(): number;
  };
  totalItems: Observable<number>;
  items: Observable<unknown[]>;
  filter: Observable<unknown>;
  /** Merges into the filter without loading. */
  updateFilter(filter: Record<string, unknown>): void;
  /** Merges into the filter and loads the collection (debounced by Umbraco). */
  setFilter(filter: Record<string, unknown>): void;
  /** May be undefined while the collection is being set up. */
  manifest?: { alias?: string };
}

export const FORCE_FALLBACK_KEY = "listNavigator:forceFallback";

type Bag = Record<string, unknown>;

function isObject(value: unknown): value is Bag {
  return (typeof value === "object" || typeof value === "function") && value !== null;
}

function isFunction(value: unknown): boolean {
  return typeof value === "function";
}

function isObservable(value: unknown): boolean {
  return isObject(value) && isFunction(value.subscribe);
}

/** The pagination element class: it must have a `render` function on its prototype. */
export function isPaginationClassShape(ctor: unknown): ctor is { prototype: { render(): unknown } } {
  return typeof ctor === "function" && isObject(ctor.prototype) && isFunction((ctor.prototype as Bag).render);
}

/** The collection context class (UmbDefaultCollectionContext): it must have a `setConfig` function on its prototype. */
export function isContextClassShape(ctor: unknown): ctor is { prototype: { setConfig(config: unknown): unknown } } {
  return typeof ctor === "function" && isObject(ctor.prototype) && isFunction((ctor.prototype as Bag).setConfig);
}

/**
 * The collection context as every supported Umbraco version has it. Does not require `getFilter`
 * or `interactionMemory` (17.7.0+/18.2.0+ only) nor a `manifest` value (may be undefined at first).
 */
export function isCollectionContextShape(ctx: unknown): ctx is CollectionContextLike {
  try {
    if (!isObject(ctx)) return false;
    const pagination = ctx.pagination;
    return (
      isObject(pagination) &&
      isObservable(pagination.currentPage) &&
      isObservable(pagination.totalPages) &&
      isFunction(pagination.setCurrentPageNumber) &&
      isFunction(pagination.setPageSize) &&
      isFunction(pagination.getPageSize) &&
      isObservable(ctx.totalItems) &&
      isObservable(ctx.items) &&
      isObservable(ctx.filter) &&
      isFunction(ctx.updateFilter) &&
      isFunction(ctx.setFilter)
    );
  } catch {
    return false;
  }
}

/** Dev flag (spec §9): `localStorage["listNavigator:forceFallback"] = "1"` acts as a failed shape check. */
export function isFallbackForced(storage: Storage): boolean {
  try {
    return storage.getItem(FORCE_FALLBACK_KEY) === "1";
  } catch {
    return false;
  }
}

/**
 * A collection context the config patch can work with: the fields the bar uses, plus the controller methods
 * `consumeContext` (to find the parent entity) and `getHostElement` (to skip modals).
 */
export function isConfigurableContextShape(
  ctx: unknown,
): ctx is CollectionContextLike & {
  consumeContext(token: unknown, callback: (instance: unknown) => void): unknown;
  getHostElement(): Element | undefined;
} {
  try {
    return isCollectionContextShape(ctx) && isFunction((ctx as unknown as Bag).consumeContext) && isFunction((ctx as unknown as Bag).getHostElement);
  } catch {
    return false;
  }
}
