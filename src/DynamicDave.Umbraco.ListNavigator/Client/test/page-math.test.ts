import { describe, expect, it } from "vitest";
import {
  PAGE_SIZES, itemRange, pageForFirstItem, pageSizeOptions, parseGoTo, shouldRender, stepAvailable, stepTarget, visiblePages,
} from "../src/core/page-math";

describe("pageSizeOptions", () => {
  it("returns the defaults when configured is in the list", () => {
    expect(pageSizeOptions(50)).toEqual([...PAGE_SIZES]);
  });
  it("adds a custom size sorted", () => {
    expect(pageSizeOptions(75)).toEqual([25, 50, 75, 100, 250, 500]);
    expect(pageSizeOptions(1000)).toEqual([25, 50, 100, 250, 500, 1000]);
  });
});

describe("visiblePages", () => {
  it("clamps at the start", () => expect(visiblePages(1, 10)).toEqual([1, 2, 3]));
  it("clamps at the end", () => expect(visiblePages(10, 10)).toEqual([8, 9, 10]));
  it("shows 5 in the middle", () => expect(visiblePages(5, 10)).toEqual([3, 4, 5, 6, 7]));
  it("single page", () => expect(visiblePages(1, 1)).toEqual([1]));
});

describe("stepTarget / stepAvailable", () => {
  it("clamps", () => {
    expect(stepTarget(5, 240, -10)).toBe(1);
    expect(stepTarget(235, 240, 10)).toBe(240);
    expect(stepTarget(1, 240, 100)).toBe(101);
    expect(stepTarget(200, 240, 100)).toBe(240);
    expect(stepTarget(1, 1, 1)).toBe(1);
  });
  it("available when total > |delta|", () => {
    expect(stepAvailable(240, 100)).toBe(true);
    expect(stepAvailable(240, -100)).toBe(true);
    expect(stepAvailable(100, 100)).toBe(false);
    expect(stepAvailable(10, 10)).toBe(false);
    expect(stepAvailable(11, -10)).toBe(true);
  });
});

describe("pageForFirstItem", () => {
  it("pageForFirstItem_keeps_first_visible_item", () => {
    expect(pageForFirstItem(1000, 50)).toBe(21);
    expect(pageForFirstItem(0, 50)).toBe(1);
    expect(pageForFirstItem(49, 50)).toBe(1);
    expect(pageForFirstItem(50, 50)).toBe(2);
  });
});

describe("itemRange", () => {
  it("first, middle and partial last page", () => {
    expect(itemRange(1, 50, 320)).toEqual({ from: 1, to: 50 });
    expect(itemRange(3, 50, 320)).toEqual({ from: 101, to: 150 });
    expect(itemRange(7, 50, 320)).toEqual({ from: 301, to: 320 });
  });
  it("empty list", () => expect(itemRange(1, 50, 0)).toEqual({ from: 0, to: 0 }));
});

describe("parseGoTo", () => {
  it("accepts a valid page, trimmed", () => expect(parseGoTo(" 12 ", 240)).toEqual({ ok: true, page: 12 }));
  it("accepts boundaries", () => {
    expect(parseGoTo("1", 240)).toEqual({ ok: true, page: 1 });
    expect(parseGoTo("240", 240)).toEqual({ ok: true, page: 240 });
  });
  it("rejects out of range", () => {
    expect(parseGoTo("0", 240)).toEqual({ ok: false, reason: "outOfRange" });
    expect(parseGoTo("241", 240)).toEqual({ ok: false, reason: "outOfRange" });
  });
  it("rejects non numbers", () => {
    expect(parseGoTo("", 240)).toEqual({ ok: false, reason: "notANumber" });
    expect(parseGoTo("abc", 240)).toEqual({ ok: false, reason: "notANumber" });
    expect(parseGoTo("1.5", 240)).toEqual({ ok: false, reason: "notANumber" });
  });
});

describe("shouldRender", () => {
  it("shouldRender_keeps_bar_when_custom_size_fits_one_page", () => {
    expect(shouldRender(1, 500, 50)).toBe(true);
    expect(shouldRender(1, 50, 50)).toBe(false);
  });
  it("renders when more than one page", () => expect(shouldRender(2, 50, 50)).toBe(true));
});
