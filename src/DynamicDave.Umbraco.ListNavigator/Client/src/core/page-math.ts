export const PAGE_SIZES = [25, 50, 100, 250, 500] as const;

export function pageSizeOptions(configured: number): number[] {
  return [...new Set<number>([...PAGE_SIZES, configured])].sort((a, b) => a - b);
}

export function visiblePages(current: number, total: number): number[] {
  const from = Math.max(1, current - 2);
  const to = Math.min(total, current + 2);
  const pages: number[] = [];
  for (let p = from; p <= to; p++) pages.push(p);
  return pages;
}

export function stepTarget(current: number, total: number, delta: number): number {
  return Math.min(Math.max(current + delta, 1), Math.max(total, 1));
}

export function stepAvailable(total: number, delta: number): boolean {
  return total > Math.abs(delta);
}

/** Page (1-based) that contains the item at the 0-based index `firstItemIndex`. */
export function pageForFirstItem(firstItemIndex: number, newSize: number): number {
  return Math.floor(firstItemIndex / newSize) + 1;
}

export function itemRange(current: number, pageSize: number, totalItems: number): { from: number; to: number } {
  if (totalItems <= 0) return { from: 0, to: 0 };
  return { from: (current - 1) * pageSize + 1, to: Math.min(current * pageSize, totalItems) };
}

export function parseGoTo(
  input: string,
  total: number,
): { ok: true; page: number } | { ok: false; reason: "notANumber" | "outOfRange" } {
  const text = input.trim();
  if (!/^\d+$/.test(text)) return { ok: false, reason: "notANumber" };
  const page = Number(text);
  if (page < 1 || page > total) return { ok: false, reason: "outOfRange" };
  return { ok: true, page };
}

export function shouldRender(totalPages: number, chosenSize: number, configuredSize: number): boolean {
  return totalPages > 1 || chosenSize !== configuredSize;
}
