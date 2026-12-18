export type ListKind = "content" | "media" | "members" | "users" | "other";

export type Settings = { content: boolean; media: boolean; members: boolean; users: boolean; other: boolean };

export function listKindOf(collectionAlias: string | undefined): ListKind {
  switch (collectionAlias) {
    case "Umb.Collection.Document": return "content";
    case "Umb.Collection.Media": return "media";
    case "Umb.Collection.Member": return "members";
    case "Umb.Collection.User": return "users";
    default: return "other";
  }
}

export function isEnabled(settings: Settings, kind: ListKind): boolean {
  return settings[kind];
}

export function supportsJumpBar(kind: ListKind): boolean {
  return kind === "content" || kind === "media";
}
