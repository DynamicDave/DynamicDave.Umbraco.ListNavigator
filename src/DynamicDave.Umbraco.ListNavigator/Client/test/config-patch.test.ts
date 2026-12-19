// @vitest-environment happy-dom
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { configuredPageSize, installConfigPatch, originalPageSize, uninstallConfigPatch } from "../src/patch/config-patch";
import type { Settings } from "../src/core/list-kind";
import { shouldRender } from "../src/core/page-math";
import { resetWarnings } from "../src/core/warn";

const allOn: Settings = { content: true, media: true, members: true, users: true, other: true };
const DOC = "Umb.Collection.Document";
const SIZE_KEY = `listNavigator:pageSize:u1:${DOC}:p1`;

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

/** A minimal BehaviorSubject: emits the current value on subscribe. */
function state<T>(initial: T) {
  let value = initial;
  const subs = new Set<(v: T) => void>();
  return {
    get value() { return value; },
    set(v: T) { value = v; subs.forEach((s) => s(v)); },
    subscribe(cb: (v: T) => void) { subs.add(cb); cb(value); return { unsubscribe: () => void subs.delete(cb) }; },
  };
}

type Entity = { getUnique(): string | null };
type Config = { pageSize?: number; [key: string]: unknown };

/**
 * Stands in for UmbDefaultCollectionContext: a fresh class per test, as the patch mutates the prototype.
 * `entity` is what the entity context consumer hands back synchronously; undefined = not provided (yet).
 */
function makeContextClass() {
  class FakeContext {
    received: Config[] = [];
    manifest?: { alias?: string } = { alias: DOC };
    host: Element = document.createElement("umb-collection");
    entity: Entity | undefined = { getUnique: () => "p1" };
    entityCallbacks: ((ctx: Entity | undefined) => void)[] = [];
    size = 50;
    filterState = state<Record<string, unknown>>({});
    pagination = {
      currentPage: state(1),
      totalPages: state(1),
      setCurrentPageNumber: vi.fn(),
      setPageSize: vi.fn((n: number) => void (this.size = n)),
      getPageSize: () => this.size,
    };
    totalItems = state(0);
    items = state<unknown[]>([]);
    filter = this.filterState;
    updateFilter = vi.fn((f: Record<string, unknown>) => this.filterState.set({ ...this.filterState.value, ...f }));
    setFilter = vi.fn((f: Record<string, unknown>) => this.filterState.set({ ...this.filterState.value, ...f }));
    getHostElement() {
      return this.host;
    }
    consumeContext(_token: unknown, cb: (ctx: Entity | undefined) => void) {
      this.entityCallbacks.push(cb);
      if (this.host.isConnected && this.entity) cb(this.entity);
    }
    /** Fires the entity consumer again, as Umbraco does when the host connects or a provider appears. */
    provideEntity(entity: Entity) {
      this.entity = entity;
      this.entityCallbacks.forEach((cb) => cb(entity));
    }
    setConfig(config: Config) {
      this.received.push(config);
    }
    getConfig() {
      return this.received.at(-1);
    }
  }
  return FakeContext;
}

function connected<T extends { host: Element }>(ctx: T): T {
  document.body.append(ctx.host);
  return ctx;
}

beforeEach(() => {
  resetWarnings();
});

afterEach(() => {
  vi.restoreAllMocks();
  document.body.innerHTML = "";
});

describe("installConfigPatch", () => {
  it("config_patch_applies_stored_size_before_original_setConfig", () => {
    const Ctx = makeContextClass();
    expect(installConfigPatch(Ctx, () => allOn, () => "u1", memoryStorage({ [SIZE_KEY]: "500" }))).toBe(true);
    const ctx = connected(new Ctx());

    ctx.setConfig({ pageSize: 50, orderBy: "name" });

    expect(ctx.received).toEqual([{ pageSize: 500, orderBy: "name" }]);
    expect(originalPageSize(ctx)).toBe(50);
  });

  it("config_patch_uses_root_for_a_list_without_parent", () => {
    const Ctx = makeContextClass();
    installConfigPatch(Ctx, () => allOn, () => "u1", memoryStorage({ [`listNavigator:pageSize:u1:${DOC}:root`]: "250" }));
    const ctx = connected(new Ctx());
    ctx.entity = { getUnique: () => null };

    ctx.setConfig({ pageSize: 50 });

    expect(ctx.received[0].pageSize).toBe(250);
  });

  it("config_patch_ignores_size_not_in_options", () => {
    const Ctx = makeContextClass();
    installConfigPatch(Ctx, () => allOn, () => "u1", memoryStorage({ [SIZE_KEY]: "37" }));
    const ctx = connected(new Ctx());

    ctx.setConfig({ pageSize: 50 });

    expect(ctx.received[0].pageSize).toBe(50);
  });

  it("config_patch_skips_modal_contexts", () => {
    const Ctx = makeContextClass();
    installConfigPatch(Ctx, () => allOn, () => "u1", memoryStorage({ [SIZE_KEY]: "500" }));
    const ctx = new Ctx();
    const modal = document.createElement("uui-modal-sidebar");
    document.body.append(modal);
    modal.attachShadow({ mode: "open" }).append(ctx.host);

    const config = { pageSize: 50 };
    ctx.setConfig(config);

    expect(ctx.received).toEqual([config]);
    expect(ctx.received[0]).toBe(config);
  });

  it("config_patch_skips_disabled_kind", () => {
    const Ctx = makeContextClass();
    installConfigPatch(Ctx, () => ({ ...allOn, content: false }), () => "u1", memoryStorage({ [SIZE_KEY]: "500" }));
    const ctx = connected(new Ctx());

    ctx.setConfig({ pageSize: 50 });

    expect(ctx.received[0].pageSize).toBe(50);
  });

  it("config_patch_skips_unknown_user", () => {
    const Ctx = makeContextClass();
    installConfigPatch(Ctx, () => allOn, () => undefined, memoryStorage({ [SIZE_KEY]: "500" }));
    const ctx = connected(new Ctx());

    ctx.setConfig({ pageSize: 50 });

    expect(ctx.received[0].pageSize).toBe(50);
  });

  it("config_patch_applies_late_identity_once", () => {
    const Ctx = makeContextClass();
    installConfigPatch(Ctx, () => allOn, () => "u1", memoryStorage({ [SIZE_KEY]: "500" }));
    const ctx = new Ctx(); // host not connected yet: the entity context cannot be consumed

    ctx.setConfig({ pageSize: 50 });
    expect(ctx.received[0].pageSize).toBe(50);
    expect(ctx.pagination.setPageSize).not.toHaveBeenCalled();

    document.body.append(ctx.host);
    ctx.provideEntity({ getUnique: () => "p1" });

    expect(ctx.pagination.setPageSize).toHaveBeenCalledTimes(1);
    expect(ctx.pagination.setPageSize).toHaveBeenCalledWith(500);
    expect(ctx.updateFilter).toHaveBeenCalledTimes(1);
    expect(ctx.updateFilter.mock.calls[0][0]).toMatchObject({ take: 500 });
    // Umbraco 17.0.0 reads the page size from the stored config at its first request.
    expect(ctx.getConfig()?.pageSize).toBe(500);
    expect(originalPageSize(ctx)).toBe(50);

    ctx.provideEntity({ getUnique: () => "p1" });
    expect(ctx.pagination.setPageSize).toHaveBeenCalledTimes(1);
    expect(ctx.updateFilter).toHaveBeenCalledTimes(1);
  });

  it("config_patch_late_identity_inside_a_modal_keeps_the_configured_size", () => {
    // A picker's collection may be configured before its host is in the modal: the check is made again once the
    // parent is known.
    const Ctx = makeContextClass();
    installConfigPatch(Ctx, () => allOn, () => "u1", memoryStorage({ [SIZE_KEY]: "500" }));
    const ctx = new Ctx();

    ctx.setConfig({ pageSize: 50 });
    const modal = document.createElement("uui-modal-sidebar");
    document.body.append(modal);
    modal.attachShadow({ mode: "open" }).append(ctx.host);
    ctx.provideEntity({ getUnique: () => "p1" });

    expect(ctx.pagination.setPageSize).not.toHaveBeenCalled();
    expect(ctx.updateFilter).not.toHaveBeenCalled();
    expect(ctx.getConfig()?.pageSize).toBe(50);
  });

  it("config_patch_late_identity_keeps_the_remembered_page", () => {
    const Ctx = makeContextClass();
    installConfigPatch(Ctx, () => allOn, () => "u1", memoryStorage({ [SIZE_KEY]: "500" }));
    const ctx = new Ctx();
    ctx.setConfig({ pageSize: 50 });
    // Umbraco's page memory (17.7+/18.2+) turned page 3 into a skip with the configured size.
    ctx.filterState.set({ skip: 100, take: 50 });

    document.body.append(ctx.host);
    ctx.provideEntity({ getUnique: () => "p1" });

    expect(ctx.filterState.value).toMatchObject({ skip: 1000, take: 500 });
  });

  it("config_patch_falls_back_on_exception", () => {
    const warn = vi.spyOn(console, "warn").mockImplementation(() => {});
    const Ctx = makeContextClass();
    installConfigPatch(
      Ctx,
      () => {
        throw new Error("settings exploded");
      },
      () => "u1",
      memoryStorage({ [SIZE_KEY]: "500" }),
    );
    const ctx = connected(new Ctx());
    const config = { pageSize: 50 };

    ctx.setConfig(config);
    connected(new Ctx()).setConfig({ pageSize: 50 });

    expect(ctx.received).toEqual([config]);
    expect(ctx.received[0]).toBe(config);
    expect(warn).toHaveBeenCalledTimes(1);
    expect(String(warn.mock.calls[0][0])).toMatch(/^\[ListNavigator\] /);
  });

  it("config_patch_falls_back_on_context_with_the_wrong_shape", () => {
    const warn = vi.spyOn(console, "warn").mockImplementation(() => {});
    const Ctx = makeContextClass();
    installConfigPatch(Ctx, () => allOn, () => "u1", memoryStorage({ [SIZE_KEY]: "500" }));
    const ctx = connected(new Ctx());
    (ctx as unknown as Record<string, unknown>).updateFilter = undefined;

    ctx.setConfig({ pageSize: 50 });

    expect(ctx.received[0].pageSize).toBe(50);
    expect(warn).toHaveBeenCalledTimes(1);
    expect(String(warn.mock.calls[0][0])).toMatch(/^\[ListNavigator\] /);
  });

  it("config_patch_does_not_call_the_original_twice_when_it_throws", () => {
    const Ctx = makeContextClass();
    let calls = 0;
    Ctx.prototype.setConfig = function () {
      calls++;
      throw new Error("Umbraco failed");
    };
    installConfigPatch(Ctx, () => allOn, () => "u1", memoryStorage({ [SIZE_KEY]: "500" }));
    const ctx = connected(new Ctx());

    expect(() => ctx.setConfig({ pageSize: 50 })).toThrow("Umbraco failed");
    expect(calls).toBe(1);
  });

  it("config_patch_is_not_installed_without_setConfig", () => {
    class NoSetConfig {}
    expect(installConfigPatch(NoSetConfig, () => allOn, () => "u1", memoryStorage())).toBe(false);
    expect("setConfig" in NoSetConfig.prototype).toBe(false);
  });
});

describe("configuredPageSize", () => {
  it("bar_configured_size_is_the_original_not_the_stored_size", () => {
    const Ctx = makeContextClass();
    installConfigPatch(Ctx, () => allOn, () => "u1", memoryStorage({ [SIZE_KEY]: "500" }));
    const ctx = connected(new Ctx());
    ctx.setConfig({ pageSize: 50 });
    expect(ctx.getConfig()?.pageSize).toBe(500);

    const configured = configuredPageSize(ctx, 500);

    expect(configured).toBe(50);
    // One page at the stored 500 must keep the bar, so the editor can go back to 50.
    expect(shouldRender(1, 500, configured)).toBe(true);
  });

  it("falls_back_to_getConfig_then_the_first_size_seen", () => {
    expect(configuredPageSize({ getConfig: () => ({ pageSize: 40 }) }, 100)).toBe(40);
    expect(configuredPageSize({}, 100)).toBe(100);
  });
});

describe("uninstallConfigPatch", () => {
  it("config_patch_install_twice_wraps_once_and_uninstall_restores", () => {
    class Ctx { setConfig(_c: unknown) { return 1; } }
    const original = Ctx.prototype.setConfig;
    // shape check needs the real contract only for the class: setConfig on the prototype
    expect(installConfigPatch(Ctx, () => allOn, () => "u1", memoryStorage())).toBe(true);
    const wrapped = Ctx.prototype.setConfig;
    expect(installConfigPatch(Ctx, () => allOn, () => "u1", memoryStorage())).toBe(true);
    expect(Ctx.prototype.setConfig).toBe(wrapped);
    expect(uninstallConfigPatch(Ctx)).toBe(true);
    expect(Ctx.prototype.setConfig).toBe(original);
    expect(uninstallConfigPatch(Ctx)).toBe(false);
  });
});
