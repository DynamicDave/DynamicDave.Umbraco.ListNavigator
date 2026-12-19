import { describe, expect, it } from "vitest";
import { isCollectionContextShape, isContextClassShape, isFallbackForced, isPaginationClassShape } from "../src/core/shape";

const observable = () => ({ subscribe: () => ({ unsubscribe() {} }) });

/** Built like Umbraco 17.0.0: no getFilter(), no interactionMemory, manifest not set yet. */
function context17_0(): Record<string, unknown> {
  return {
    pagination: {
      currentPage: observable(),
      totalPages: observable(),
      setCurrentPageNumber() {},
      setPageSize() {},
      getPageSize: () => 50,
    },
    totalItems: observable(),
    items: observable(),
    filter: observable(),
    updateFilter() {},
    setFilter() {},
    manifest: undefined,
  };
}

function memoryStorage(values: Record<string, string>): Storage {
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

describe("isCollectionContextShape", () => {
  it("contextShape_accepts_17_0_context_without_getFilter", () => {
    const ctx = context17_0();
    expect("getFilter" in ctx).toBe(false);
    expect("interactionMemory" in ctx).toBe(false);
    expect(isCollectionContextShape(ctx)).toBe(true);
  });

  it("contextShape_accepts_newer_context_with_getFilter_and_manifest", () => {
    const ctx = { ...context17_0(), getFilter: () => ({}), interactionMemory: {}, manifest: { alias: "Umb.Collection.Document" } };
    expect(isCollectionContextShape(ctx)).toBe(true);
  });

  it("contextShape_rejects_missing_setPageSize", () => {
    const ctx = context17_0();
    delete (ctx.pagination as Record<string, unknown>).setPageSize;
    expect(isCollectionContextShape(ctx)).toBe(false);
  });

  it.each(["currentPage", "totalPages"])("contextShape_rejects_pagination_%s_that_is_not_observable", (field) => {
    const ctx = context17_0();
    (ctx.pagination as Record<string, unknown>)[field] = 1;
    expect(isCollectionContextShape(ctx)).toBe(false);
  });

  it.each(["setCurrentPageNumber", "getPageSize"])("contextShape_rejects_missing_pagination_%s", (field) => {
    const ctx = context17_0();
    delete (ctx.pagination as Record<string, unknown>)[field];
    expect(isCollectionContextShape(ctx)).toBe(false);
  });

  it.each(["totalItems", "items", "filter"])("contextShape_rejects_%s_that_is_not_observable", (field) => {
    const ctx = context17_0();
    ctx[field] = [];
    expect(isCollectionContextShape(ctx)).toBe(false);
  });

  it.each(["updateFilter", "setFilter"])("contextShape_rejects_missing_%s", (field) => {
    const ctx = context17_0();
    delete ctx[field];
    expect(isCollectionContextShape(ctx)).toBe(false);
  });

  it.each([undefined, null, 42, "ctx", {}])("contextShape_rejects_%s", (value) => {
    expect(isCollectionContextShape(value)).toBe(false);
  });

  it("contextShape_rejects_context_whose_getter_throws", () => {
    const ctx = context17_0();
    Object.defineProperty(ctx, "items", { get() { throw new Error("boom"); } });
    expect(isCollectionContextShape(ctx)).toBe(false);
  });
});

describe("isPaginationClassShape", () => {
  it("accepts_a_class_with_prototype_render", () => {
    class WithRender { render() { return null; } }
    expect(isPaginationClassShape(WithRender)).toBe(true);
  });

  it.each([
    ["undefined", undefined],
    ["a class without render", class {}],
    ["a class whose render is not a function", Object.assign(function () {}, { prototype: { render: 1 } })],
    ["a plain object", { prototype: { render() {} } }],
  ])("rejects_%s", (_name, ctor) => {
    expect(isPaginationClassShape(ctor)).toBe(false);
  });
});

describe("isFallbackForced", () => {
  it("is_true_when_flag_is_1", () => {
    expect(isFallbackForced(memoryStorage({ "listNavigator:forceFallback": "1" }))).toBe(true);
  });

  it.each([[{}], [{ "listNavigator:forceFallback": "0" }], [{ "listNavigator:forceFallback": "true" }]])(
    "is_false_otherwise_%#",
    (values) => {
      expect(isFallbackForced(memoryStorage(values))).toBe(false);
    },
  );

  it("is_false_when_storage_throws", () => {
    const storage = { getItem: () => { throw new Error("denied"); } } as unknown as Storage;
    expect(isFallbackForced(storage)).toBe(false);
  });
});

describe("isContextClassShape", () => {
  it("accepts_a_class_with_prototype_setConfig", () => {
    class WithSetConfig { setConfig() {} }
    expect(isContextClassShape(WithSetConfig)).toBe(true);
  });

  it.each([
    ["undefined", undefined],
    ["a class without setConfig", class {}],
    ["a class whose setConfig is not a function", Object.assign(function () {}, { prototype: { setConfig: 1 } })],
    ["a plain object", { prototype: { setConfig() {} } }],
  ])("rejects_%s", (_name, ctor) => {
    expect(isContextClassShape(ctor)).toBe(false);
  });
});
