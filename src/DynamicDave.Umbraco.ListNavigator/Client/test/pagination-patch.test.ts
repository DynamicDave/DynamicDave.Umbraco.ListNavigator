// @vitest-environment happy-dom
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { render, type TemplateResult } from "@umbraco-cms/backoffice/external/lit";
import { installPaginationPatch, uninstallPaginationPatch } from "../src/patch/pagination-patch";
import type { Settings } from "../src/core/list-kind";
import { resetWarnings } from "../src/core/warn";

const ORIGINAL = Symbol("original render");
const BAR_TAG = "list-navigator-bar";
const allOn: Settings = { content: true, media: true, members: true, users: true, other: true };

const observable = () => ({ subscribe: () => ({ unsubscribe() {} }) });
function context(alias: string | undefined): Record<string, unknown> {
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
    manifest: alias === undefined ? undefined : { alias },
  };
}

let tagCounter = 0;
/** Stands in for UmbCollectionPaginationElement: a fresh class per test, as the patch mutates the prototype. */
function makePaginationClass() {
  class FakePagination extends HTMLElement {
    _collectionContext?: unknown;
    render(): unknown {
      return ORIGINAL;
    }
  }
  customElements.define(`fake-pagination-${++tagCounter}`, FakePagination);
  return FakePagination;
}

function connected<T extends HTMLElement>(el: T): T {
  document.body.append(el);
  return el;
}

function isBar(result: unknown): boolean {
  const template = result as TemplateResult;
  return Array.isArray(template?.strings) && template.strings.join("").includes(`<${BAR_TAG}`);
}

beforeEach(() => {
  resetWarnings();
});

afterEach(() => {
  vi.restoreAllMocks();
  document.body.innerHTML = "";
});

describe("installPaginationPatch", () => {
  it("patch_renders_bar_for_enabled_kind", () => {
    const Pagination = makePaginationClass();
    expect(installPaginationPatch(Pagination, () => allOn, BAR_TAG)).toBe(true);

    const el = connected(new Pagination());
    const ctx = context("Umb.Collection.Document");
    el._collectionContext = ctx;

    const result = el.render() as TemplateResult;
    expect(isBar(result)).toBe(true);
    expect(result.strings.join("")).toContain(".collectionContext=");
    expect(result.values).toEqual([ctx]);
  });

  it("patch_bar_template_renders_with_lit_and_binds_the_context", () => {
    const Pagination = makePaginationClass();
    installPaginationPatch(Pagination, () => allOn, BAR_TAG);
    const el = connected(new Pagination());
    const ctx = context("Umb.Collection.Document");
    el._collectionContext = ctx;

    const container = document.createElement("div");
    render(el.render(), container);
    render(el.render(), container); // same template again: Lit reuses it

    const bars = container.querySelectorAll(BAR_TAG);
    expect(bars.length).toBe(1);
    expect((bars[0] as unknown as { collectionContext: unknown }).collectionContext).toBe(ctx);
  });

  it("patch_rejects_an_invalid_bar_tag", () => {
    const Pagination = makePaginationClass();
    expect(installPaginationPatch(Pagination, () => allOn, "not a tag><script")).toBe(false);
    const el = connected(new Pagination());
    el._collectionContext = context("Umb.Collection.Document");
    expect(el.render()).toBe(ORIGINAL);
  });

  it("patch_renders_original_for_disabled_kind", () => {
    const Pagination = makePaginationClass();
    installPaginationPatch(Pagination, () => ({ ...allOn, members: false }), BAR_TAG);

    const members = connected(new Pagination());
    members._collectionContext = context("Umb.Collection.Member");
    const users = connected(new Pagination());
    users._collectionContext = context("Umb.Collection.User");

    expect(members.render()).toBe(ORIGINAL);
    expect(isBar(users.render())).toBe(true);
  });

  it("patch_renders_original_inside_modal", () => {
    const Pagination = makePaginationClass();
    installPaginationPatch(Pagination, () => allOn, BAR_TAG);

    const modal = document.createElement("uui-modal-sidebar");
    document.body.append(modal);
    const shadow = modal.attachShadow({ mode: "open" });
    const el = new Pagination();
    shadow.append(el);
    el._collectionContext = context("Umb.Collection.User");

    expect(el.render()).toBe(ORIGINAL);
  });

  it("patch_renders_original_when_context_fails_shape", () => {
    vi.spyOn(console, "warn").mockImplementation(() => {});
    const Pagination = makePaginationClass();
    installPaginationPatch(Pagination, () => allOn, BAR_TAG);

    const el = connected(new Pagination());
    expect(el.render()).toBe(ORIGINAL); // no context yet
    const ctx = context("Umb.Collection.Document");
    delete (ctx.pagination as Record<string, unknown>).setPageSize;
    el._collectionContext = ctx;
    expect(el.render()).toBe(ORIGINAL);
  });

  it("patch_warns_once_for_a_context_with_the_wrong_shape_but_not_for_a_missing_one", () => {
    const warn = vi.spyOn(console, "warn").mockImplementation(() => {});
    const Pagination = makePaginationClass();
    installPaginationPatch(Pagination, () => allOn, BAR_TAG);

    const waiting = connected(new Pagination()); // context not consumed yet
    expect(waiting.render()).toBe(ORIGINAL);
    expect(warn).not.toHaveBeenCalled();

    const ctx = context("Umb.Collection.Document");
    delete (ctx.pagination as Record<string, unknown>).setPageSize;
    const wrong = connected(new Pagination());
    wrong._collectionContext = ctx;
    const other = connected(new Pagination());
    other._collectionContext = ctx;

    expect(wrong.render()).toBe(ORIGINAL);
    expect(wrong.render()).toBe(ORIGINAL);
    expect(other.render()).toBe(ORIGINAL);
    expect(warn).toHaveBeenCalledTimes(1);
    expect(String(warn.mock.calls[0][0])).toMatch(/^\[ListNavigator\] /);
  });

  it("patch_warns_once_when_a_rendered_element_never_gets_a_context", async () => {
    // A rename of `_collectionContext` (or a move to a #private field) would leave every element without one
    vi.useFakeTimers();
    try {
      const warn = vi.spyOn(console, "warn").mockImplementation(() => {});
      const Pagination = makePaginationClass();
      installPaginationPatch(Pagination, () => allOn, BAR_TAG);

      const late = connected(new Pagination());
      expect(late.render()).toBe(ORIGINAL);
      late._collectionContext = context("Umb.Collection.Document"); // arrives in time
      const detached = new Pagination();
      detached.render();
      await vi.advanceTimersByTimeAsync(10_000);
      expect(warn).not.toHaveBeenCalled();

      const renamed = connected(new Pagination());
      const another = connected(new Pagination());
      renamed.render();
      renamed.render();
      another.render();
      await vi.advanceTimersByTimeAsync(10_000);
      expect(warn).toHaveBeenCalledTimes(1);
      expect(String(warn.mock.calls[0][0])).toMatch(/^\[ListNavigator\] .*context/);
    } finally {
      vi.useRealTimers();
    }
  });

  it("patch_falls_back_after_exception_and_warns_once", () => {
    const warn = vi.spyOn(console, "warn").mockImplementation(() => {});
    const Pagination = makePaginationClass();
    let calls = 0;
    installPaginationPatch(
      Pagination,
      () => {
        calls++;
        throw new Error("settings exploded");
      },
      BAR_TAG,
    );

    const el = connected(new Pagination());
    el._collectionContext = context("Umb.Collection.Document");

    expect(el.render()).toBe(ORIGINAL);
    expect(el.render()).toBe(ORIGINAL);
    expect(warn).toHaveBeenCalledTimes(1);
    expect(String(warn.mock.calls[0][0])).toMatch(/^\[ListNavigator\] /);
    expect(calls).toBe(1); // the failed instance is not retried
  });

  it("patch_keeps_other_instances_on_the_bar_after_one_fails", () => {
    vi.spyOn(console, "warn").mockImplementation(() => {});
    const Pagination = makePaginationClass();
    installPaginationPatch(Pagination, () => allOn, BAR_TAG);

    const broken = connected(new Pagination());
    const ctx = context("Umb.Collection.Document");
    Object.defineProperty(ctx, "manifest", { get() { throw new Error("boom"); } });
    broken._collectionContext = ctx;
    const healthy = connected(new Pagination());
    healthy._collectionContext = context("Umb.Collection.Document");

    expect(broken.render()).toBe(ORIGINAL);
    expect(isBar(healthy.render())).toBe(true);
  });

  it("patch_is_not_installed_when_render_missing", () => {
    class NoRender extends HTMLElement {}
    customElements.define(`fake-no-render-${++tagCounter}`, NoRender);

    expect(installPaginationPatch(NoRender as never, () => allOn, BAR_TAG)).toBe(false);
    expect("render" in NoRender.prototype).toBe(false);
  });

  it("patch_reaches_instances_created_before_install", () => {
    const Pagination = makePaginationClass();
    const early = connected(new Pagination());
    early._collectionContext = context("Umb.Collection.Media");

    installPaginationPatch(Pagination, () => allOn, BAR_TAG);

    expect(isBar(early.render())).toBe(true);
  });
});

describe("uninstallPaginationPatch", () => {
  it("patch_install_twice_wraps_once_and_uninstall_restores", () => {
    const Pagination = makePaginationClass();
    const original = Pagination.prototype.render;
    expect(installPaginationPatch(Pagination, () => allOn, BAR_TAG)).toBe(true);
    const wrapped = Pagination.prototype.render;
    expect(installPaginationPatch(Pagination, () => allOn, BAR_TAG)).toBe(true);
    expect(Pagination.prototype.render).toBe(wrapped);
    expect(uninstallPaginationPatch(Pagination)).toBe(true);
    expect(Pagination.prototype.render).toBe(original);
    expect(uninstallPaginationPatch(Pagination)).toBe(false);
  });
});
