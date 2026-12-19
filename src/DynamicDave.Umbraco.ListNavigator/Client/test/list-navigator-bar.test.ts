// @vitest-environment happy-dom
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";

// happy-dom has no ElementInternals; UUI's form controls (uui-select, uui-input) only need these few members.
vi.hoisted(() => {
  const proto = HTMLElement.prototype as unknown as { attachInternals?: () => unknown };
  if (typeof proto.attachInternals !== "function") {
    proto.attachInternals = () => ({
      setFormValue() {},
      setValidity() {},
      checkValidity: () => true,
      reportValidity: () => true,
      form: null,
      labels: [],
      validity: { valid: true },
      validationMessage: "",
      willValidate: true,
    });
  }
});

vi.mock("@umbraco-cms/backoffice/current-user", () => ({ UMB_CURRENT_USER_CONTEXT: "user" }));
vi.mock("@umbraco-cms/backoffice/entity", () => ({ UMB_ENTITY_CONTEXT: "entity" }));
vi.mock("../src/api/sdk.gen.js", () => ({ ListNavigatorService: {} }));

import "../src/ui/list-navigator-bar.element";
import type { ListNavigatorBarElement } from "../src/ui/list-navigator-bar.element";
import { resetWarnings } from "../src/core/warn";

type Version = "17.0" | "17.7";

function state<T>(initial: T) {
  let value = initial;
  const subs = new Set<(v: T) => void>();
  return {
    getValue: () => value,
    setValue(v: T) {
      value = v;
      subs.forEach((s) => s(v));
    },
    subscribe(cb: (v: T) => void) {
      subs.add(cb);
      cb(value);
      return { unsubscribe: () => void subs.delete(cb) };
    },
  };
}

interface Filter {
  skip?: number;
  take?: number;
  [key: string]: unknown;
}

/**
 * A stand-in for UmbDefaultCollectionContext + UmbPaginationManager that keeps the parts the bar relies on:
 * - `updateFilter` only sets the filter; `setFilter` sets it and loads (debounced by 100 ms);
 * - a page change calls `setFilter({ skip })`, from 17.7.0/18.2.0/19 only when the skip differs from the filter's.
 */
function collection(version: Version, totalItems: number, pageSize: number) {
  const pageSizeState = state(pageSize);
  const totalPages = state(1);
  const currentPage = state(1);
  const total = state(0);
  const items = state<unknown[]>([]);
  const filter = state<Filter>({ skip: 0, take: pageSize });
  const requests: Filter[] = [];
  let skip = 0;
  let timer: ReturnType<typeof setTimeout> | undefined;

  const recalc = () => {
    const pages = Math.max(1, Math.ceil(total.getValue() / pageSizeState.getValue()));
    totalPages.setValue(pages);
    if (currentPage.getValue() > pages) pagination.setCurrentPageNumber(pages);
  };

  const pagination = {
    currentPage,
    totalPages,
    getPageSize: () => pageSizeState.getValue(),
    setPageSize(size: number) {
      pageSizeState.setValue(size);
      recalc();
    },
    setTotalItems(count: number) {
      total.setValue(count);
      recalc();
    },
    setCurrentPageNumber(page: number) {
      const clamped = Math.min(Math.max(page, 1), totalPages.getValue());
      currentPage.setValue(clamped);
      skip = Math.max(0, (clamped - 1) * pageSizeState.getValue());
      onPageChange();
    },
    getSkip: () => skip,
  };

  const request = () => {
    const f = filter.getValue();
    requests.push({ skip: f.skip, take: f.take });
    const from = f.skip ?? 0;
    const count = Math.max(0, Math.min(f.take ?? 0, totalItems - from));
    items.setValue(Array.from({ length: count }, (_, i) => from + i));
    total.setValue(totalItems);
    pagination.setTotalItems(totalItems);
  };

  const ctx = {
    manifest: { alias: "Umb.Collection.Document" },
    pagination,
    totalItems: total,
    items,
    filter,
    loadCollection() {
      if (timer) clearTimeout(timer);
      timer = setTimeout(() => {
        timer = undefined;
        request();
      }, 100);
    },
    setFilter(part: Filter) {
      filter.setValue({ ...filter.getValue(), ...part });
      ctx.loadCollection();
    },
    updateFilter(part: Filter) {
      filter.setValue({ ...filter.getValue(), ...part });
    },
    requests,
  };

  function onPageChange() {
    if (version === "17.7" && filter.getValue().skip === skip) return;
    ctx.setFilter({ skip });
  }

  request(); // the initial load
  requests.length = 0;
  return ctx;
}

type Ctx = ReturnType<typeof collection>;

async function mount(ctx: Ctx): Promise<ListNavigatorBarElement> {
  const bar = document.createElement("list-navigator-bar") as ListNavigatorBarElement;
  bar.collectionContext = ctx;
  document.body.appendChild(bar);
  await bar.updateComplete;
  return bar;
}

async function goTo(ctx: Ctx, page: number) {
  ctx.pagination.setCurrentPageNumber(page);
  await vi.advanceTimersByTimeAsync(150);
  ctx.requests.length = 0;
}

async function chooseSize(bar: ListNavigatorBarElement, size: number) {
  const select = bar.shadowRoot!.querySelector("uui-select") as unknown as HTMLElement & { value: string };
  expect(select).toBeTruthy();
  select.value = String(size);
  select.dispatchEvent(new Event("change"));
  await vi.advanceTimersByTimeAsync(150);
  await bar.updateComplete;
}

describe("list-navigator-bar page size", () => {
  beforeEach(() => {
    vi.useFakeTimers();
    resetWarnings();
    localStorage.clear();
    sessionStorage.clear(); // the bar keeps the page per list in sessionStorage
  });
  afterEach(() => {
    document.body.innerHTML = "";
    vi.useRealTimers();
  });

  for (const version of ["17.0", "17.7"] as const) {
    describe(`on Umbraco ${version}`, () => {
      it("bar_page_size_on_page_one_reloads_with_new_take", async () => {
        const ctx = collection(version, 12000, 50);
        const bar = await mount(ctx);

        await chooseSize(bar, 250);

        expect(ctx.requests).toEqual([{ skip: 0, take: 250 }]);
        expect(ctx.items.getValue()).toHaveLength(250);
        expect(ctx.pagination.getPageSize()).toBe(250);
      });

      it("bar_page_size_with_aligned_first_item_reloads_once", async () => {
        const ctx = collection(version, 12000, 50);
        const bar = await mount(ctx);
        await goTo(ctx, 21); // items 1001–1050

        await chooseSize(bar, 250);

        expect(ctx.requests).toEqual([{ skip: 1000, take: 250 }]);
        expect(ctx.items.getValue()).toHaveLength(250);
        expect(ctx.items.getValue()[0]).toBe(1000);
      });

      it("bar_page_size_with_moved_skip_reloads_once", async () => {
        const ctx = collection(version, 12000, 50);
        const bar = await mount(ctx);
        await goTo(ctx, 22); // items 1051–1100 → page 5 of 250 starts at 1001

        await chooseSize(bar, 250);

        expect(ctx.requests).toEqual([{ skip: 1000, take: 250 }]);
      });

      it("bar_page_size_down_reloads_with_smaller_take", async () => {
        const ctx = collection(version, 12000, 250);
        const bar = await mount(ctx);

        await chooseSize(bar, 50);

        expect(ctx.requests).toEqual([{ skip: 0, take: 50 }]);
        expect(ctx.items.getValue()).toHaveLength(50);
      });
    });
  }
});

describe("list-navigator-bar shortcuts", () => {
  beforeEach(() => {
    vi.useFakeTimers();
    resetWarnings();
    localStorage.clear();
    sessionStorage.clear();
  });
  afterEach(() => {
    document.body.innerHTML = "";
    vi.useRealTimers();
  });

  /** happy-dom does no layout; the bar treats a null offsetParent as hidden. */
  function visible(bar: ListNavigatorBarElement) {
    Object.defineProperty(bar, "offsetParent", { configurable: true, get: () => document.body });
  }

  function press(key: string): KeyboardEvent {
    const event = new KeyboardEvent("keydown", { key, bubbles: true, cancelable: true, composed: true });
    document.body.dispatchEvent(event);
    return event;
  }

  it("bar_shortcut_moves_page_when_the_bar_shows", async () => {
    const ctx = collection("17.7", 12000, 50);
    const bar = await mount(ctx);
    visible(bar);

    const event = press("]");
    await vi.advanceTimersByTimeAsync(150);

    expect(event.defaultPrevented).toBe(true);
    expect(ctx.requests).toEqual([{ skip: 50, take: 50 }]);
  });

  it("bar_shortcut_leaves_keys_alone_when_the_bar_shows_nothing", async () => {
    const ctx = collection("17.7", 30, 50); // one page at the configured size: no bar
    const bar = await mount(ctx);
    visible(bar);
    expect(bar.shadowRoot!.querySelector(".paging")).toBeNull();

    for (const key of ["[", "]", "{", "}", "g"]) {
      expect(press(key).defaultPrevented, key).toBe(false);
    }
  });
});

describe("list-navigator-bar accessibility", () => {
  beforeEach(() => {
    vi.useFakeTimers();
    localStorage.clear();
    sessionStorage.clear();
  });
  afterEach(() => {
    document.body.innerHTML = "";
    vi.useRealTimers();
  });

  it("bar_range_is_announced_politely", async () => {
    const bar = await mount(collection("17.7", 12000, 50));
    expect(bar.shadowRoot!.querySelector(".range")!.getAttribute("aria-live")).toBe("polite");
  });

  it("bar_go_to_field_names_its_error", async () => {
    const bar = await mount(collection("17.7", 12000, 50));
    const input = bar.shadowRoot!.querySelector("uui-input") as unknown as HTMLElement & { value: string };
    const label = input.getAttribute("label")!;
    input.value = "abc";
    input.dispatchEvent(new Event("input"));
    input.dispatchEvent(new KeyboardEvent("keydown", { key: "Enter" }));
    await bar.updateComplete;

    const error = bar.shadowRoot!.querySelector(".error")!.textContent!.trim();
    expect(error).not.toBe("");
    expect(input.getAttribute("label")).toBe(`${label}: ${error}`);
  });
});
