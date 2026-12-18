const warned = new Set<string>();

export function warnOnce(message: string, error?: unknown): void {
  if (warned.has(message)) return;
  warned.add(message);
  if (error === undefined) console.warn(`[ListNavigator] ${message}`);
  else console.warn(`[ListNavigator] ${message}`, error);
}

/** For tests only. */
export function resetWarnings(): void {
  warned.clear();
}
