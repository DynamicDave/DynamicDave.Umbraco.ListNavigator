import { describe, expect, it } from "vitest";
import { isEnabled, listKindOf, supportsJumpBar, type Settings } from "../src/core/list-kind";

describe("listKindOf", () => {
  it.each([
    ["Umb.Collection.Document", "content"],
    ["Umb.Collection.Media", "media"],
    ["Umb.Collection.Member", "members"],
    ["Umb.Collection.User", "users"],
    ["Umb.Collection.DataType", "other"],
    [undefined, "other"],
  ])("%s -> %s", (alias, kind) => {
    expect(listKindOf(alias as string | undefined)).toBe(kind);
  });
});

describe("isEnabled / supportsJumpBar", () => {
  const s: Settings = { content: true, media: false, members: true, users: false, other: true };
  it("reads the flag per kind", () => {
    expect(isEnabled(s, "content")).toBe(true);
    expect(isEnabled(s, "media")).toBe(false);
    expect(isEnabled(s, "users")).toBe(false);
    expect(isEnabled(s, "other")).toBe(true);
  });
  it("jump bar only for content and media", () => {
    expect(supportsJumpBar("content")).toBe(true);
    expect(supportsJumpBar("media")).toBe(true);
    expect(supportsJumpBar("members")).toBe(false);
    expect(supportsJumpBar("users")).toBe(false);
    expect(supportsJumpBar("other")).toBe(false);
  });
});
