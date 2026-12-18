import { html } from "@umbraco-cms/backoffice/external/lit";
import { isEnabled, listKindOf, type Settings } from "../core/list-kind.js";
import { isInsideModal } from "../core/modal.js";
import { isCollectionContextShape, isPaginationClassShape } from "../core/shape.js";
import { warnOnce } from "../core/warn.js";

type PaginationInstance = Element & { _collectionContext?: unknown };

const CUSTOM_ELEMENT_NAME = /^[a-z][a-z0-9._]*-[a-z0-9._-]*$/;

/**
 * Lit template strings for `<barTag .collectionContext=${ctx}></barTag>`. Built once per install, so Lit
 * caches the template; the `raw` own property is what Lit checks for a genuine template strings array
 * (the same thing lit/static-html does for `unsafeStatic`).
 */
function barTemplateStrings(barTag: string): TemplateStringsArray {
  const strings = [`<${barTag} .collectionContext=`, `></${barTag}>`];
  return Object.assign(strings, { raw: [...strings] }) as unknown as TemplateStringsArray;
}

/**
 * Wraps the `render` of Umbraco's `umb-collection-pagination` class so it draws our bar instead.
 * Lit calls `render()` through the prototype, so instances that already exist are reached too.
 * Returns false, and installs nothing, when the class does not have the expected shape.
 */
export function installPaginationPatch(
  ctor: { prototype: { render(): unknown } },
  getSettings: () => Settings,
  barTag: string,
): boolean {
  if (!isPaginationClassShape(ctor) || !CUSTOM_ELEMENT_NAME.test(barTag)) return false;

  const original = ctor.prototype.render;
  const strings = barTemplateStrings(barTag);
  const failed = new WeakSet<object>();

  ctor.prototype.render = function (this: PaginationInstance): unknown {
    let ctx: unknown;
    let useBar = false;
    if (!failed.has(this)) {
      try {
        const candidate = this._collectionContext;
        if (isCollectionContextShape(candidate)) {
          ctx = candidate;
          useBar = !isInsideModal(this) && isEnabled(getSettings(), listKindOf(candidate.manifest?.alias));
        } else if (candidate !== undefined && candidate !== null) {
          // No context yet is normal (it arrives through consumeContext); one with another shape is not.
          warnOnce("collection context not recognised; using Umbraco's bar");
        }
      } catch (error) {
        failed.add(this);
        warnOnce("the paging bar failed; using Umbraco's bar", error);
      }
    }
    return useBar ? html(strings, ctx) : original.call(this);
  };
  return true;
}
