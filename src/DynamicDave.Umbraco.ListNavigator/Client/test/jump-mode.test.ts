import { describe, expect, it } from "vitest";
import { LETTERS, buildJumpQuery, jumpMode, yearsBetween } from "../src/core/jump-mode";
import type { ListKind } from "../src/core/list-kind";

describe("jumpMode", () => {
  const kinds: ListKind[] = ["content", "media", "members", "users", "other"];
  it.each(kinds)("maps order fields for %s", (kind) => {
    const jumpable = kind === "content" || kind === "media";
    expect(jumpMode(kind, "name")).toBe(jumpable ? "letters" : null);
    expect(jumpMode(kind, "createDate")).toBe(jumpable ? "months" : null);
    expect(jumpMode(kind, "updateDate")).toBe(jumpable ? "months" : null);
    expect(jumpMode(kind, "sortOrder")).toBeNull();
    expect(jumpMode(kind, "price")).toBeNull();
    expect(jumpMode(kind, undefined)).toBeNull();
  });
  it("members sorted by name has no jump bar", () => {
    expect(jumpMode("members", "name")).toBeNull();
  });
});

describe("LETTERS", () => {
  it("is # then A-Z", () => {
    expect(LETTERS).toHaveLength(27);
    expect(LETTERS[0]).toBe("#");
    expect(LETTERS[1]).toBe("A");
    expect(LETTERS[26]).toBe("Z");
  });
});

describe("buildJumpQuery", () => {
  const filter = { orderBy: "name", orderDirection: "Descending", orderCulture: "nl-NL", filter: "red", dataTypeId: "dt-1" };

  it("buildJumpQuery_passes_filter_order_and_culture", () => {
    const args = buildJumpQuery("content", filter, "parent-1", 50, { letter: "M" });
    expect(args.path).toEqual({ parentKey: "parent-1" });
    expect(args.query).toEqual({
      orderBy: "name",
      orderDirection: "Descending",
      orderCulture: "nl-NL",
      filter: "red",
      dataTypeId: "dt-1",
      pageSize: 50,
      letter: "M",
    });
  });

  it("media has no culture and no parentKey at the root", () => {
    const args = buildJumpQuery("media", filter, null, 25, { letter: "A" });
    expect(args.path).toBeUndefined();
    expect(args.query).not.toHaveProperty("orderCulture");
    expect(args.query.parentKey).toBeUndefined();
    expect(args.query.filter).toBe("red");
  });

  it("media passes the parent key in the query", () => {
    expect(buildJumpQuery("media", {}, "m-1", 25, { letter: "A" }).query.parentKey).toBe("m-1");
  });

  it("passes year and month for a date target and normalises direction", () => {
    const args = buildJumpQuery("content", { orderBy: "createDate", orderDirection: "desc" }, "p", 100, { year: 2023, month: 3 });
    expect(args.query).toMatchObject({ orderBy: "createDate", orderDirection: "Descending", year: 2023, month: 3, pageSize: 100 });
    expect(args.query).not.toHaveProperty("letter");
  });

  it("buildJumpQuery_defaults_document_culture_to_en_US_like_Umbraco", () => {
    expect(buildJumpQuery("content", { orderBy: "name" }, "p", 25, { letter: "B" }).query.orderCulture).toBe("en-US");
  });

  it("leaves out an empty filter and an unknown direction", () => {
    const args = buildJumpQuery("content", { filter: "" }, "p", 25, { letter: "B" });
    expect(args.query).not.toHaveProperty("filter");
    expect(args.query).not.toHaveProperty("orderDirection");
  });
});

describe("yearsBetween", () => {
  it("is ascending and inclusive", () => {
    expect(yearsBetween("2021-05-01T00:00:00Z", "2024-02-01T00:00:00Z")).toEqual([2021, 2022, 2023, 2024]);
  });
  it("handles a single year", () => {
    expect(yearsBetween("2023-01-01T00:00:00Z", "2023-12-31T00:00:00Z")).toEqual([2023]);
  });
  it("sorts when first is later than last", () => {
    expect(yearsBetween("2024-01-01T00:00:00Z", "2022-01-01T00:00:00Z")).toEqual([2022, 2023, 2024]);
  });
  it("is empty when either is null or unparsable", () => {
    expect(yearsBetween(null, "2023-01-01T00:00:00Z")).toEqual([]);
    expect(yearsBetween("2023-01-01T00:00:00Z", null)).toEqual([]);
    expect(yearsBetween("nope", "2023-01-01T00:00:00Z")).toEqual([]);
  });
});
