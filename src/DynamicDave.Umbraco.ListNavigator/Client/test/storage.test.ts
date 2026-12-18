import { describe, expect, it } from "vitest";
import { pageKey, pageSizeKey, readPage, readPageSize, writePage, writePageSize } from "../src/core/storage";

function fake(): Storage {
  const m = new Map<string, string>();
  return {
    get length() { return m.size; },
    clear: () => m.clear(),
    getItem: (k) => (m.has(k) ? m.get(k)! : null),
    key: (i) => [...m.keys()][i] ?? null,
    removeItem: (k) => void m.delete(k),
    setItem: (k, v) => void m.set(k, String(v)),
  };
}
function throwing(): Storage {
  const boom = () => { throw new Error("denied"); };
  return { length: 0, clear: boom, getItem: boom, key: boom, removeItem: boom, setItem: boom };
}

describe("keys", () => {
  it("pageSizeKey_separates_users", () => {
    expect(pageSizeKey("u1", "Umb.Collection.Document", "p1")).toBe("listNavigator:pageSize:u1:Umb.Collection.Document:p1");
    expect(pageSizeKey("u1", "a", null)).toBe("listNavigator:pageSize:u1:a:root");
    expect(pageSizeKey("u1", "a", null)).not.toBe(pageSizeKey("u2", "a", null));
  });
  it("pageKey", () => {
    expect(pageKey("a", "p1")).toBe("listNavigator:page:a:p1");
    expect(pageKey("a", null)).toBe("listNavigator:page:a:root");
  });
});

describe("page size", () => {
  const allowed = [25, 50, 100];
  it("round trips", () => {
    const s = fake();
    writePageSize(s, "k", 100);
    expect(readPageSize(s, "k", allowed)).toBe(100);
  });
  it("undefined for missing, non-number or not allowed", () => {
    const s = fake();
    expect(readPageSize(s, "k", allowed)).toBeUndefined();
    s.setItem("k", "abc");
    expect(readPageSize(s, "k", allowed)).toBeUndefined();
    s.setItem("k", "75");
    expect(readPageSize(s, "k", allowed)).toBeUndefined();
  });
});

describe("page", () => {
  it("round trips", () => {
    const s = fake();
    writePage(s, "p", 12);
    expect(readPage(s, "p", 400)).toBe(12);
  });
  it("readPage_clamps_to_total_pages", () => {
    const s = fake();
    s.setItem("p", "865");
    expect(readPage(s, "p", 400)).toBe(400);
    s.setItem("p", "0");
    expect(readPage(s, "p", 400)).toBe(1);
    s.setItem("p", "abc");
    expect(readPage(s, "p", 400)).toBeUndefined();
    expect(readPage(fake(), "missing", 400)).toBeUndefined();
  });
});

describe("storage exceptions are swallowed", () => {
  it("never throws", () => {
    const s = throwing();
    expect(() => writePageSize(s, "k", 50)).not.toThrow();
    expect(() => writePage(s, "k", 2)).not.toThrow();
    expect(readPageSize(s, "k", [50])).toBeUndefined();
    expect(readPage(s, "k", 10)).toBeUndefined();
  });
});
