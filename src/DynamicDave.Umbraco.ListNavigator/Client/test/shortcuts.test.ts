import { beforeEach, describe, expect, it, vi } from "vitest";
import { shortcutAction } from "../src/core/shortcuts";
import { resetWarnings, warnOnce } from "../src/core/warn";

const base = { key: "", altKey: false, ctrlKey: false, metaKey: false, shiftKey: false, targetIsEditable: false };

describe("shortcutAction", () => {
  it("maps keys", () => {
    expect(shortcutAction({ ...base, key: "[" })).toBe("prev");
    expect(shortcutAction({ ...base, key: "]" })).toBe("next");
    expect(shortcutAction({ ...base, key: "{", shiftKey: true })).toBe("back10");
    expect(shortcutAction({ ...base, key: "}", shiftKey: true })).toBe("forward10");
    expect(shortcutAction({ ...base, key: "g" })).toBe("goTo");
  });
  it("ignores other keys", () => expect(shortcutAction({ ...base, key: "x" })).toBeNull());
  it("ignores editable targets", () => {
    expect(shortcutAction({ ...base, key: "g", targetIsEditable: true })).toBeNull();
    expect(shortcutAction({ ...base, key: "[", targetIsEditable: true })).toBeNull();
  });
  it("ignores alt, ctrl and meta", () => {
    for (const m of ["altKey", "ctrlKey", "metaKey"] as const) {
      expect(shortcutAction({ ...base, key: "[", [m]: true })).toBeNull();
      expect(shortcutAction({ ...base, key: "g", [m]: true })).toBeNull();
    }
  });
});

describe("warnOnce", () => {
  beforeEach(() => resetWarnings());
  it("prefixes and warns once per distinct message", () => {
    const spy = vi.spyOn(console, "warn").mockImplementation(() => {});
    const err = new Error("x");
    warnOnce("a", err);
    warnOnce("a");
    warnOnce("b");
    expect(spy).toHaveBeenCalledTimes(2);
    expect(spy.mock.calls[0][0]).toBe("[ListNavigator] a");
    expect(spy.mock.calls[0][1]).toBe(err);
    spy.mockRestore();
  });
});

import { isEditableElement, shortcutFromEvent } from "../src/core/shortcuts";

describe("shortcutFromEvent", () => {
  const ev = { key: "]", altKey: false, ctrlKey: false, metaKey: false, shiftKey: false };
  it("works on a plain layout", () => expect(shortcutFromEvent(ev, false)).toBe("next"));
  it("ignores ctrl+alt without AltGraph", () => {
    expect(shortcutFromEvent({ ...ev, altKey: true, ctrlKey: true, getModifierState: () => false }, false)).toBeNull();
  });
  it("accepts ctrl+alt when AltGraph is active", () => {
    const e = { ...ev, altKey: true, ctrlKey: true, getModifierState: (k: string) => k === "AltGraph" };
    expect(shortcutFromEvent(e, false)).toBe("next");
  });
  it("still rejects meta with AltGraph", () => {
    const e = { ...ev, metaKey: true, getModifierState: () => true };
    expect(shortcutFromEvent(e, false)).toBeNull();
  });
  it("respects editable targets", () => expect(shortcutFromEvent(ev, true)).toBeNull());
});

describe("isEditableElement", () => {
  it("recognises inputs and contenteditable", () => {
    expect(isEditableElement({ localName: "input" })).toBe(true);
    expect(isEditableElement({ localName: "uui-input" })).toBe(true);
    expect(isEditableElement({ localName: "div", isContentEditable: true })).toBe(true);
  });
  it("rejects others", () => {
    expect(isEditableElement({ localName: "div" })).toBe(false);
    expect(isEditableElement(null)).toBe(false);
  });
});
