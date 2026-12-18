export type ShortcutAction = "prev" | "next" | "back10" | "forward10" | "goTo";

export function shortcutAction(e: {
  key: string;
  altKey: boolean;
  ctrlKey: boolean;
  metaKey: boolean;
  shiftKey: boolean;
  targetIsEditable: boolean;
}): ShortcutAction | null {
  if (e.targetIsEditable || e.altKey || e.ctrlKey || e.metaKey) return null;
  switch (e.key) {
    case "[": return "prev";
    case "]": return "next";
    case "{": return "back10";
    case "}": return "forward10";
    case "g": return "goTo";
    default: return null;
  }
}

/** The parts of a KeyboardEvent the shortcut logic needs. */
export interface KeyEventLike {
  key: string;
  altKey: boolean;
  ctrlKey: boolean;
  metaKey: boolean;
  shiftKey: boolean;
  getModifierState?(key: string): boolean;
}

/**
 * Maps a keyboard event to a shortcut. AltGr layouts (e.g. German) report ctrl+alt for `[` and `]`;
 * when AltGraph is active those two flags are ignored so the characters still work.
 */
export function shortcutFromEvent(e: KeyEventLike, targetIsEditable: boolean): ShortcutAction | null {
  const altGraph = typeof e.getModifierState === "function" && e.getModifierState("AltGraph");
  return shortcutAction({
    key: e.key,
    altKey: altGraph ? false : e.altKey,
    ctrlKey: altGraph ? false : e.ctrlKey,
    metaKey: e.metaKey,
    shiftKey: e.shiftKey,
    targetIsEditable,
  });
}

/** True for elements the user types into: input, textarea, select or contenteditable. */
export function isEditableElement(el: unknown): boolean {
  if (typeof el !== "object" || el === null) return false;
  const node = el as { localName?: string; isContentEditable?: boolean };
  const tag = node.localName ?? "";
  return (
    tag === "input" || tag === "textarea" || tag === "select" ||
    tag.startsWith("uui-input") || tag === "uui-textarea" || tag === "uui-select" ||
    node.isContentEditable === true
  );
}
