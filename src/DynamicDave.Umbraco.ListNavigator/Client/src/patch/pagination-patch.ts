import { html } from "@umbraco-cms/backoffice/external/lit";
import { isEnabled, listKindOf, type Settings } from "../core/list-kind.js";
import { isInsideModal } from "../core/modal.js";
import { isCollectionContextShape, isPaginationClassShape } from "../core/shape.js";
import { warnOnce } from "../core/warn.js";

type PaginationInstance = Element & { _collectionContext?: unknown };

/** Per patched prototype: the original `render` and our wrapper, for uninstall and to wrap only once. */
const installed = new WeakMap<object, { original: () => unknown; wrapper: () => unknown }>();

const CUSTOM_ELEMENT_NAME = /^[a-z][a-z0-9._]*-[a-z0-9._-]*$/;

/** How long a connected paging element may render without a collection context before that counts as a rename. */
export const MISSING_CONTEXT_DELAY_MS = 5000;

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
  if (installed.has(ctor.prototype)) return true; // already wrapped: never wrap twice

  const original = ctor.prototype.render;
  const strings = barTemplateStrings(barTag);
  const failed = new WeakSet<object>();
  const watched = new WeakSet<object>();

  // No context at first is normal (it arrives through consumeContext). A connected element that still has none a
  // while after it rendered means Umbraco renamed `_collectionContext` or made it private: say so once (spec §4.1).
  const watchForContext = (el: PaginationInstance) => {
    if (watched.has(el) || !el.isConnected) return;
    watched.add(el);
    setTimeout(() => {
      try {
        if (el.isConnected && (el._collectionContext === undefined || el._collectionContext === null)) {
          warnOnce("the paging element has no collection context; using Umbraco's bar");
        }
      } catch {
        // never let the check itself break anything
      }
    }, MISSING_CONTEXT_DELAY_MS);
  };

  const wrapper = function (this: PaginationInstance): unknown {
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
        } else {
          watchForContext(this);
        }
      } catch (error) {
        failed.add(this);
        warnOnce("the paging bar failed; using Umbraco's bar", error);
      }
    }
    return useBar ? html(strings, ctx) : original.call(this);
  };
  ctor.prototype.render = wrapper;
  installed.set(ctor.prototype, { original, wrapper });
  return true;
}

/**
 * Puts Umbraco's original `render` back. Returns false when nothing of ours is installed, or when another
 * patch has wrapped `render` on top of ours (it is then left alone rather than cutting that patch out).
 */
export function uninstallPaginationPatch(ctor: { prototype: { render(): unknown } }): boolean {
  const entry = installed.get(ctor.prototype);
  if (!entry) return false;
  installed.delete(ctor.prototype);
  if (ctor.prototype.render !== entry.wrapper) return false;
  ctor.prototype.render = entry.original;
  return true;
}
