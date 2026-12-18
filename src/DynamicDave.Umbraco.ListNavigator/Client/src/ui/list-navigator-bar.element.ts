import { css, customElement, html, nothing, property, state, type PropertyValues } from "@umbraco-cms/backoffice/external/lit";
import { UmbLitElement } from "@umbraco-cms/backoffice/lit-element";
import { itemRange, shouldRender } from "../core/page-math.js";
import type { CollectionContextLike } from "../core/shape.js";

export const LIST_NAVIGATOR_BAR_TAG = "list-navigator-bar";

/**
 * The paging bar drawn in place of Umbraco's `umb-collection-pagination`.
 * Placeholder: shows the item range only; the full bar follows.
 */
@customElement(LIST_NAVIGATOR_BAR_TAG)
export class ListNavigatorBarElement extends UmbLitElement {
  @property({ attribute: false })
  collectionContext?: CollectionContextLike;

  @state() private _currentPage = 1;
  @state() private _totalPages = 1;
  @state() private _totalItems = 0;
  @state() private _pageSize = 0;

  override willUpdate(changed: PropertyValues<this>) {
    if (changed.has("collectionContext")) this.#observeContext();
  }

  #observeContext() {
    const ctx = this.collectionContext;
    this.observe(ctx?.pagination.currentPage, (page) => (this._currentPage = page ?? 1), "lnCurrentPage");
    this.observe(ctx?.pagination.totalPages, (total) => (this._totalPages = total ?? 1), "lnTotalPages");
    this.observe(ctx?.totalItems, (total) => (this._totalItems = total ?? 0), "lnTotalItems");
    // The page size has no observable of its own; a size change always goes with a filter update.
    this.observe(ctx?.filter, () => (this._pageSize = ctx?.pagination.getPageSize() ?? 0), "lnFilter");
  }

  override render() {
    if (!this.collectionContext || !shouldRender(this._totalPages, this._pageSize, this._pageSize)) return nothing;
    const { from, to } = itemRange(this._currentPage, this._pageSize, this._totalItems);
    return html`<div class="range">${from}–${to} / ${this._totalItems}</div>`;
  }

  static override styles = [
    css`
      :host {
        display: block;
        margin-top: var(--uui-size-layout-1);
      }
    `,
  ];
}

export default ListNavigatorBarElement;

declare global {
  interface HTMLElementTagNameMap {
    "list-navigator-bar": ListNavigatorBarElement;
  }
}
