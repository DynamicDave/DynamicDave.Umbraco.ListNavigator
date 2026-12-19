import { readdirSync, readFileSync, statSync } from "node:fs";
import { join } from "node:path";
import { describe, expect, it } from "vitest";
import { manifests } from "../src/manifests.js";

const src = join(__dirname, "..", "src");
const cultures = readdirSync(join(src, "localization"))
  .filter((f) => f.endsWith(".ts"))
  .map((f) => f.replace(/\.ts$/, ""));

function walk(dir: string): string[] {
  return readdirSync(dir).flatMap((n) => {
    const p = join(dir, n);
    return statSync(p).isDirectory() ? walk(p) : p.endsWith(".ts") ? [p] : [];
  });
}

describe("localization", () => {
  it("has localization files", () => {
    expect(cultures).toContain("en");
    expect(cultures).toContain("nl");
  });

  it.each(cultures)("registers a localization manifest for %s", async (culture) => {
    const m = (manifests as any[]).filter((x) => x.type === "localization" && x.meta?.culture === culture);
    expect(m).toHaveLength(1);
    const mod = await m[0].js();
    expect(mod.default.ddListNavigator).toBeTypeOf("object");
  });

  it("every term used in the source exists in every language", async () => {
    const used = new Set<string>();
    for (const f of walk(src).filter((p) => !p.includes("localization"))) {
      for (const m of readFileSync(f, "utf8").matchAll(/ddListNavigator_(\w+)/g)) used.add(m[1]);
    }
    expect(used.size).toBeGreaterThan(5);
    for (const culture of cultures) {
      const mod = await import(`../src/localization/${culture}.ts`);
      const keys = Object.keys(mod.default.ddListNavigator);
      for (const k of used) expect(keys, `${culture}: ${k}`).toContain(k);
    }
  });
});
