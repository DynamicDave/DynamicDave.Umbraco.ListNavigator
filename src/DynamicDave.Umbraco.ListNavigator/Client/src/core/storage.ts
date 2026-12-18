export function pageSizeKey(userUnique: string, alias: string, parentUnique: string | null): string {
  return `listNavigator:pageSize:${userUnique}:${alias}:${parentUnique ?? "root"}`;
}

export function pageKey(alias: string, parentUnique: string | null): string {
  return `listNavigator:page:${alias}:${parentUnique ?? "root"}`;
}

function readInt(storage: Storage, key: string): number | undefined {
  try {
    const raw = storage.getItem(key);
    if (raw === null || !/^\d+$/.test(raw.trim())) return undefined;
    return Number(raw);
  } catch {
    return undefined;
  }
}

function write(storage: Storage, key: string, value: number): void {
  try {
    storage.setItem(key, String(value));
  } catch {
    // private mode or quota: ignore
  }
}

export function readPageSize(storage: Storage, key: string, allowed: number[]): number | undefined {
  const size = readInt(storage, key);
  return size !== undefined && allowed.includes(size) ? size : undefined;
}

export function writePageSize(storage: Storage, key: string, size: number): void {
  write(storage, key, size);
}

export function readPage(storage: Storage, key: string, totalPages: number): number | undefined {
  const page = readInt(storage, key);
  if (page === undefined) return undefined;
  return Math.min(Math.max(page, 1), Math.max(totalPages, 1));
}

export function writePage(storage: Storage, key: string, page: number): void {
  write(storage, key, page);
}
