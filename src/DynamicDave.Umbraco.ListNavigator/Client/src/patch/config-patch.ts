/*
 * Applies the user's stored page size where Umbraco configures a collection: `setConfig` on the prototype of
 * `UmbDefaultCollectionContext`, so the size is in effect before the first request (spec §4.1b).
 *
 * Spike over the backoffice sources of 17.0.0, 17.8.3, 18.0.0, 18.4.0 and 19.0.0 (collection-default.context,
 * collection.element, collection-default.element, the extension element-and-api initializer, and the document,
 * media, member and user collection contexts, none of which override setConfig, _configure or the manifest):
 *
 * - When `setConfig` runs: `umb-collection` creates the context through UmbExtensionElementAndApiInitializer and
 *   calls `setConfig(config)` from `apiChanged`, and again whenever its `config` property changes. Nothing else
 *   calls it. 17.0.0 only stores the config; `_configure()` runs lazily inside the first `_requestCollection`
 *   and takes both `pagination.setPageSize` and `filter.take` from `config.pageSize`. 17.8.3, 18.0.0, 18.4.0
 *   and 19.0.0 run `_configure()` inside `setConfig`: `setPageSize(config.pageSize ?? 50)`, `take` from
 *   `getPageSize()`, then (17.7+/18.2+/19 only) the page memory turns the remembered page number into a `skip`
 *   with that same page size. 17.8.3+/18.4+/19 set the interaction memories before the config.
 * - When `manifest` is set: in every version the initializer assigns `api.manifest = manifest` right after
 *   creating the context and before the callback that leads to `setConfig`, so the collection alias is known
 *   whenever `setConfig` runs through `umb-collection`.
 * - When the parent unique is available: the context consumes `UMB_ENTITY_CONTEXT` in its constructor (17.0.0
 *   reads `getUnique()` once, later versions observe `unique`). The consumer answers synchronously when the
 *   host (`umb-collection`) is connected and an entity context is provided above it: workspaces and the
 *   default workspace kind used by the section roots (unique null). If it is not answered at `setConfig`, it is
 *   answered when the host connects or the provider appears, which is still before the first request.
 * - When the first request goes out: `umb-collection-default` (the collection's element, rendered after
 *   `apiChanged`) consumes the collection context and calls `loadCollection()`, debounced by 100 ms;
 *   `_requestCollection` then waits for the repository. Filter changes before that only restart the debounce.
 *
 * So `setConfig` is the right hook in all five versions: passing `{ ...config, pageSize: stored }` makes 17.0.0
 * configure itself with the stored size at its first request, makes the other versions configure with it right
 * away, and makes Umbraco's page memory convert page numbers with the size they were stored with. When the
 * parent is not known yet, the original gets a copy of the config, and the stored size is applied once the
 * entity context answers: in that copy (17.0.0 reads it at the first request) and through
 * `pagination.setPageSize` plus `updateFilter({ take, skip })` (the others), with a remembered skip converted
 * to the new size by page number. Every version: one request, at the stored size.
 *
 * This is the 19.x line (Umbraco 19 only); the 18.0.x line for Umbraco 17 and 18 lives on `umbraco-17-18`. The
 * paths for 17.x/18.x above are kept: they cost nothing and keep both lines' patches the same. Diff 18.4.0 →
 * 19.0.0: `collection-default.context` only lost the deprecated `requestCollection`, `getLastSelectedView` and
 * `setLastSelectedView`; `setConfig`, `_configure`, `pagination`, `getFilter`, `updateFilter` and the page memory
 * are unchanged, and `collection-pagination.element` (its `render` and `_collectionContext`) and the pagination
 * manager are identical. Nothing here relies on the removed members.
 */
import { UMB_ENTITY_CONTEXT } from "@umbraco-cms/backoffice/entity";
import { isEnabled, listKindOf, type Settings } from "../core/list-kind.js";
import { isInsideModal } from "../core/modal.js";
import { pageSizeOptions } from "../core/page-math.js";
import { isConfigurableContextShape, isContextClassShape } from "../core/shape.js";
import { pageSizeKey, readPageSize } from "../core/storage.js";
import { warnOnce } from "../core/warn.js";

type Config = { pageSize?: unknown; [key: string]: unknown };

type Deps = {
  getSettings: () => Settings;
  getUserUnique: () => string | undefined;
  storage: Storage;
};

type ConfigurableContext = {
  manifest?: { alias?: string };
  pagination: { setPageSize(size: number): void; getPageSize(): number };
  filter: { subscribe(cb: (value: unknown) => void): { unsubscribe(): void } };
  updateFilter(filter: Record<string, unknown>): void;
  consumeContext(token: unknown, callback: (instance: unknown) => void): unknown;
  getHostElement(): Element | undefined;
};

type ListState = {
  watching: boolean;
  parentKnown: boolean;
  parent: string | null;
  /** The config copy handed to Umbraco while the parent was unknown; the stored size goes in once it is known. */
  pending?: Config;
};

/** Umbraco's own default when a collection config has no page size. */
const DEFAULT_PAGE_SIZE = 50;

const originals = new WeakMap<object, number>();
/** Per patched prototype: the original `setConfig` and our wrapper, for uninstall and to wrap only once. */
const installedPatches = new WeakMap<object, { original: (config: unknown) => unknown; wrapper: (config: unknown) => unknown }>();
const states = new WeakMap<object, ListState>();

/** The page size the list is configured with, recorded before the config patch replaced it with a stored size. */
export function originalPageSize(ctx: object): number | undefined {
  return originals.get(ctx);
}

/**
 * The list's configured page size, for the bar's size options and visibility: the original size recorded by the
 * config patch, else the context's config, else the first size seen.
 */
export function configuredPageSize(ctx: object, firstSeen: number): number {
  const original = originals.get(ctx);
  if (original) return original;
  const config = (ctx as { getConfig?: () => { pageSize?: number } | undefined }).getConfig?.();
  return config?.pageSize || firstSeen;
}

function isPageSize(value: unknown): value is number {
  return typeof value === "number" && Number.isInteger(value) && value > 0;
}

function isConfig(value: unknown): value is Config {
  return typeof value === "object" && value !== null && !Array.isArray(value);
}

function stateOf(ctx: object): ListState {
  let state = states.get(ctx);
  if (!state) {
    state = { watching: false, parentKnown: false, parent: null };
    states.set(ctx, state);
  }
  return state;
}

function storedSize(ctx: ConfigurableContext, parent: string | null, deps: Deps): number | undefined {
  const alias = ctx.manifest?.alias;
  const user = deps.getUserUnique();
  if (!alias || !user) return undefined;
  if (!isEnabled(deps.getSettings(), listKindOf(alias))) return undefined;
  const configured = originals.get(ctx) ?? DEFAULT_PAGE_SIZE;
  return readPageSize(deps.storage, pageSizeKey(user, alias, parent), pageSizeOptions(configured));
}

function currentFilter(ctx: ConfigurableContext): Record<string, unknown> {
  let value: unknown;
  ctx.filter.subscribe((v) => (value = v)).unsubscribe();
  return isConfig(value) ? value : {};
}

/** The parent became known after `setConfig`: put the stored size in, once. */
function applyPending(ctx: ConfigurableContext, state: ListState, deps: Deps): void {
  const copy = state.pending;
  if (!copy) return;
  state.pending = undefined;
  if (isInsideModal(ctx.getHostElement() ?? null)) return;

  const size = storedSize(ctx, state.parent, deps);
  if (size === undefined || size === copy.pageSize) return;

  const oldSize = ctx.pagination.getPageSize();
  copy.pageSize = size; // 17.0.0 configures itself from this object at its first request
  ctx.pagination.setPageSize(size);
  const skip = currentFilter(ctx).skip;
  // A page remembered by Umbraco was turned into a skip with the old size; keep the same page number.
  ctx.updateFilter(
    typeof skip === "number" && skip > 0 && isPageSize(oldSize)
      ? { take: size, skip: Math.floor(skip / oldSize) * size }
      : { take: size },
  );
}

function watchParent(ctx: ConfigurableContext, state: ListState, deps: Deps): void {
  if (state.watching) return;
  state.watching = true;
  ctx.consumeContext(UMB_ENTITY_CONTEXT, (entity) => {
    if (!entity) return;
    try {
      const unique = (entity as { getUnique?: () => unknown }).getUnique?.();
      state.parent = typeof unique === "string" ? unique : null;
      state.parentKnown = true;
      applyPending(ctx, state, deps);
    } catch (error) {
      warnOnce("applying the stored page size failed; using the configured page size", error);
    }
  });
  // The consumer answers synchronously when a provider exists; a connected host without one is a root list,
  // which is also what the bar sees (no entity context means "root").
  if (!state.parentKnown && ctx.getHostElement()?.isConnected) {
    state.parentKnown = true;
    state.parent = null;
  }
}

/** Decides which config Umbraco gets. Throws only on unexpected errors; the caller then uses `config` as is. */
function prepareConfig(ctx: unknown, config: unknown, deps: Deps): unknown {
  if (!isConfig(config)) return config;
  if (!isConfigurableContextShape(ctx)) {
    warnOnce("collection context not recognised; the stored page size applies after the first load");
    return config;
  }
  const context = ctx as unknown as ConfigurableContext;
  originals.set(context, isPageSize(config.pageSize) ? config.pageSize : DEFAULT_PAGE_SIZE);
  if (isInsideModal(context.getHostElement() ?? null)) return config;

  const state = stateOf(context);
  state.pending = undefined;
  watchParent(context, state, deps);

  if (state.parentKnown) {
    const size = storedSize(context, state.parent, deps);
    return size === undefined || size === config.pageSize ? config : { ...config, pageSize: size };
  }
  const copy = { ...config };
  state.pending = copy;
  return copy;
}

/**
 * Wraps `setConfig` of Umbraco's collection context class so a stored page size is in the config Umbraco applies.
 * Returns false, and installs nothing, when the class does not have the expected shape.
 */
export function installConfigPatch(
  ctor: unknown,
  getSettings: () => Settings,
  getUserUnique: () => string | undefined,
  storage: Storage,
): boolean {
  if (!isContextClassShape(ctor)) return false;
  if (installedPatches.has(ctor.prototype)) return true; // already wrapped: never wrap twice
  const original = ctor.prototype.setConfig;
  const deps: Deps = { getSettings, getUserUnique, storage };

  const wrapper = function (this: unknown, config: unknown): unknown {
    let effective = config;
    try {
      effective = prepareConfig(this, config, deps);
    } catch (error) {
      effective = config;
      warnOnce("applying the stored page size failed; using the configured page size", error);
    }
    return original.call(this, effective);
  };
  ctor.prototype.setConfig = wrapper;
  installedPatches.set(ctor.prototype, { original, wrapper });
  return true;
}

/**
 * Puts Umbraco's original `setConfig` back. Returns false when nothing of ours is installed, or when another
 * patch has wrapped `setConfig` on top of ours (it is then left alone rather than cutting that patch out).
 */
export function uninstallConfigPatch(ctor: unknown): boolean {
  if (!isContextClassShape(ctor)) return false;
  const entry = installedPatches.get(ctor.prototype);
  if (!entry) return false;
  installedPatches.delete(ctor.prototype);
  if (ctor.prototype.setConfig !== entry.wrapper) return false;
  ctor.prototype.setConfig = entry.original;
  return true;
}
