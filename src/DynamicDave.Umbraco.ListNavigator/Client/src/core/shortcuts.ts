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
