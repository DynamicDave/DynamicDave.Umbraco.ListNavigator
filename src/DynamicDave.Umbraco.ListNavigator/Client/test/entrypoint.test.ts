// @vitest-environment happy-dom
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { TemplateResult } from "@umbraco-cms/backoffice/external/lit";
import { resetWarnings } from "../src/core/warn";

const ORIGINAL_RENDER = Symbol("original render");
const ORIGINAL_SET_CONFIG = Symbol("original setConfig");

const mocks = vi.hoisted(() => {
  class FakeContext {
    setConfig(_config: unknown): unknown {
      return Symbol.for("original setConfig");
    }
  }
  return {
    FakeContext,
    settings: vi.fn(),
    configureClient: vi.fn(),
  };
});

vi.mock("@umbraco-cms/backoffice/auth", () => ({ UMB_AUTH_CONTEXT: "auth" }));
vi.mock("@umbraco-cms/backoffice/current-user", () => ({ UMB_CURRENT_USER_CONTEXT: "user" }));
vi.mock("@umbraco-cms/backoffice/entity", () => ({ UMB_ENTITY_CONTEXT: "entity" }));
vi.mock("@umbraco-cms/backoffice/collection", () => ({ UmbDefaultCollectionContext: mocks.FakeContext }));
vi.mock("../src/api/client.gen.js", () => ({ client: { setConfig: vi.fn() } }));
vi.mock("../src/api/sdk.gen.js", () => ({ ListNavigatorService: { settings: mocks.settings } }));
vi.mock("../src/ui/list-navigator-bar.element.js", () => ({ LIST_NAVIGATOR_BAR_TAG: "list-navigator-bar" }));

import { onInit, onUnload } from "../src/entrypoints/entrypoint";

const observable = () => ({ subscribe: () => ({ unsubscribe() {} }) });
function context(alias: string): Record<string, unknown> {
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
    manifest: { alias },
  };
}

function isBar(result: unknown): boolean {
  const strings = (result as TemplateResult)?.strings;
  return Array.isArray(strings) && strings.join("").includes("<list-navigator-bar");
}

const host = {
  getContext: async () => ({ configureClient: mocks.configureClient }),
  consumeContext: () => {},
} as never;

let tagCounter = 0;
let Pagination: { new (): HTMLElement & { _collectionContext?: unknown; render(): unknown }; prototype: { render(): unknown } };

/** A fresh pagination element class per test, registered under the tag the entry point waits for. */
function definePagination(): void {
  tagCounter++;
  class FakePagination extends HTMLElement {
    _collectionContext?: unknown;
    render(): unknown {
      return ORIGINAL_RENDER;
    }
  }
  customElements.define(`fake-pagination-${tagCounter}`, FakePagination);
  Pagination = FakePagination as never;
  // The entry point looks the class up by name; swap the registry lookup for this test's class.
  vi.spyOn(customElements, "whenDefined").mockResolvedValue(FakePagination as never);
  vi.spyOn(customElements, "get").mockReturnValue(FakePagination as never);
}

async function settle(): Promise<void> {
  for (let i = 0; i < 10; i++) await Promise.resolve();
}

beforeEach(() => {
  resetWarnings();
  mocks.settings.mockReset();
  mocks.FakeContext.prototype.setConfig = function () {
    return ORIGINAL_SET_CONFIG;
  };
  definePagination();
});

afterEach(async () => {
  await (onUnload as (h: unknown, r: unknown) => unknown)(host, undefined);
  vi.restoreAllMocks();
  document.body.innerHTML = "";
});

describe("entrypoint", () => {
  it("entrypoint_uses_defaults_when_settings_fail", async () => {
    const warn = vi.spyOn(console, "warn").mockImplementation(() => {});
    mocks.settings.mockRejectedValue(new Error("500"));
    await onInit(host, undefined as never);
    await settle();

    const el = new Pagination();
    document.body.append(el);
    el._collectionContext = context("Umb.Collection.Member");
    expect(isBar(el.render())).toBe(true); // every kind on
    expect(warn.mock.calls.some((c) => String(c[0]).startsWith("[ListNavigator]"))).toBe(true);
  });

  it("entrypoint_uses_defaults_when_settings_are_empty", async () => {
    vi.spyOn(console, "warn").mockImplementation(() => {});
    mocks.settings.mockResolvedValue({ data: undefined });
    await onInit(host, undefined as never);
    await settle();

    const el = new Pagination();
    document.body.append(el);
    el._collectionContext = context("Umb.Collection.Document");
    expect(isBar(el.render())).toBe(true);
  });

  it("entrypoint_warns_when_pagination_element_not_recognised", async () => {
    const warn = vi.spyOn(console, "warn").mockImplementation(() => {});
    mocks.settings.mockResolvedValue({ data: {} });
    class Odd extends HTMLElement {} // no render()
    vi.spyOn(customElements, "whenDefined").mockResolvedValue(Odd as never);
    vi.spyOn(customElements, "get").mockReturnValue(Odd as never);
    await onInit(host, undefined as never);
    await settle();

    expect(warn).toHaveBeenCalledWith(expect.stringContaining("[ListNavigator] paging bar not recognised"));
  });

  it("entrypoint_installs_nothing_twice", async () => {
    mocks.settings.mockResolvedValue({ data: {} });
    await onInit(host, undefined as never);
    await settle();
    const render = Pagination.prototype.render;
    const setConfig = mocks.FakeContext.prototype.setConfig;

    await onInit(host, undefined as never);
    await settle();
    expect(Pagination.prototype.render).toBe(render);
    expect(mocks.FakeContext.prototype.setConfig).toBe(setConfig);

    // One wrap each: unloading once puts the originals back.
    await (onUnload as (h: unknown, r: unknown) => unknown)(host, undefined);
    const el = new Pagination();
    el._collectionContext = context("Umb.Collection.Document");
    expect(el.render()).toBe(ORIGINAL_RENDER);
    expect(new mocks.FakeContext().setConfig({})).toBe(ORIGINAL_SET_CONFIG);
  });

  it("entrypoint_onUnload_restores_original_methods", async () => {
    const originalRender = Pagination.prototype.render;
    const originalSetConfig = mocks.FakeContext.prototype.setConfig;
    mocks.settings.mockResolvedValue({ data: {} });
    await onInit(host, undefined as never);
    await settle();
    expect(Pagination.prototype.render).not.toBe(originalRender);
    expect(mocks.FakeContext.prototype.setConfig).not.toBe(originalSetConfig);

    await (onUnload as (h: unknown, r: unknown) => unknown)(host, undefined);
    expect(Pagination.prototype.render).toBe(originalRender);
    expect(mocks.FakeContext.prototype.setConfig).toBe(originalSetConfig);
  });

  it("entrypoint_unload_before_the_element_is_defined_installs_nothing_later", async () => {
    let define!: (c: unknown) => void;
    vi.spyOn(customElements, "whenDefined").mockReturnValue(new Promise((r) => (define = r)) as never);
    mocks.settings.mockResolvedValue({ data: {} });
    const originalRender = Pagination.prototype.render;
    await onInit(host, undefined as never);
    await settle();
    await (onUnload as (h: unknown, r: unknown) => unknown)(host, undefined);
    define(Pagination);
    await settle();
    expect(Pagination.prototype.render).toBe(originalRender);
  });
});
