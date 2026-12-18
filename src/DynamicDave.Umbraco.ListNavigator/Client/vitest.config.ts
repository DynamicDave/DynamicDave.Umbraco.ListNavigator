import { defineConfig } from "vitest/config";

export default defineConfig({
  test: {
    environment: "node", // DOM tests opt in per file with `// @vitest-environment happy-dom`
    include: ["test/**/*.test.ts"],
  },
});
