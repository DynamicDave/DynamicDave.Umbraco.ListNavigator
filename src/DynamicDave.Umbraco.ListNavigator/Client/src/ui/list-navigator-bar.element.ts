import { css, customElement, html, nothing, property, state, type PropertyValues } from "@umbraco-cms/backoffice/external/lit";
import { UmbLitElement } from "@umbraco-cms/backoffice/lit-element";
import { UMB_CURRENT_USER_CONTEXT } from "@umbraco-cms/backoffice/current-user";
import { UMB_ENTITY_CONTEXT } from "@umbraco-cms/backoffice/entity";
import {
  itemRange,
  pageForFirstItem,
  pageSizeOptions,
  parseGoTo,
  shouldRender,
  stepAvailable,
  stepTarget,
  visiblePages,
} from "../core/page-math.js";
import { jumpMode, type JumpFilter } from "../core/jump-mode.js";
import { listKindOf } from "../core/list-kind.js";
import { isModalEvent } from "../core/modal.js";
import type { CollectionContextLike } from "../core/shape.js";
import { configuredPageSize } from "../patch/config-patch.js";
import { installPageRestore } from "../patch/page-restore.js";
import { isEditableElement, shortcutFromEvent } from "../core/shortcuts.js";
import { pageSizeKey, writePageSize } from "../core/storage.js";
import { warnOnce } from "../core/warn.js";
import "./jump-bar.element.js";

export const LIST_NAVIGATOR_BAR_TAG = "list-navigator-bar";

const STEPS = [100, 10] as const;

/**
 * The paging bar drawn in place of Umbraco's `umb-collection-pagination` (spec §4.2).
 * Navigation always goes through `pagination.setCurrentPageNumber`; a page-size change also calls `setPageSize`
 * and `setFilter({ take, skip })`.
 */
@customElement(LIST_NAVIGATOR_BAR_TAG)
export class ListNavigatorBarElement extends UmbLitElement {
  @property({ attribute: false })
  collectionContext?: CollectionContextLike;

  @state() private _currentPage = 1;
  @state() private _totalPages = 1;
  @state() private _totalItems = 0;
  @state() private _pageSize = 0;
  @state() private _filter: JumpFilter = {};
  @state() private _goToError: "notANumber" | "outOfRange" | undefined;

  #configuredSize = 0;
  #userUnique: string | undefined;
  #parentUnique: string | null = null;
  #goToValue = "";
  #keydown = (e: KeyboardEvent) => this.#onKeydown(e);

  constructor() {
    super();
    this.consumeContext(UMB_CURRENT_USER_CONTEXT, (ctx) => {
      this.#userUnique = ctx?.getUnique();
    });
    this.consumeContext(UMB_ENTITY_CONTEXT, (ctx) => {
      this.#parentUnique = (ctx?.getUnique() as string | null | undefined) ?? null;
    });
  }

  override connectedCallback() {
    super.connectedCallback();
    document.addEventListener("keydown", this.#keydown);
    this.#installPageRestore();
  }

  override disconnectedCallback() {
    super.disconnectedCallback();
    document.removeEventListener("keydown", this.#keydown);
  }

  override willUpdate(changed: PropertyValues<this>) {
    if (changed.has("collectionContext")) {
      this.#observeContext();
      this.#installPageRestore();
    }
  }

  /**
   * Keeps the page after a reload. Runs once per list (installPageRestore ignores a context it already has);
   * by the time the bar connects, its entity context has answered, so the parent unique is known.
   */
  #installPageRestore() {
    const ctx = this.collectionContext;
    if (!ctx || !this.isConnected) return;
    try {
      installPageRestore(ctx, sessionStorage, this.#parentUnique);
    } catch (error) {
      warnOnce("the page could not be kept after reload", error);
    }
  }

  #observeContext() {
    const ctx = this.collectionContext;
    this.#configuredSize = 0;
    this.observe(ctx?.pagination.currentPage, (page) => (this._currentPage = page ?? 1), "lnCurrentPage");
    this.observe(ctx?.pagination.totalPages, (total) => (this._totalPages = total ?? 1), "lnTotalPages");
    this.observe(ctx?.totalItems, (total) => (this._totalItems = total ?? 0), "lnTotalItems");
    // The page size has no observable of its own; a size change always goes with a filter update.
    this.observe(
      ctx?.filter,
      (filter) => {
        this._filter = (filter ?? {}) as JumpFilter;
        this.#syncPageSize();
      },
      "lnFilter",
    );
    this.#syncPageSize();
  }

  #syncPageSize() {
    const ctx = this.collectionContext;
    if (!ctx) return;
    this._pageSize = ctx.pagination.getPageSize();
    if (!this.#configuredSize) {
      // The list's configured size, as recorded by the config patch before it applied the stored size; falls back
      // to the context's config, then to the first size seen.
      this.#configuredSize = configuredPageSize(ctx, this._pageSize);
    }
  }

  // ---- actions ----

  #goToPage(page: number) {
    this.collectionContext?.pagination.setCurrentPageNumber(page);
  }

  #step(delta: number) {
    this.#goToPage(stepTarget(this._currentPage, this._totalPages, delta));
  }

  #changePageSize(size: number) {
    const ctx = this.collectionContext;
    if (!ctx || !Number.isFinite(size) || size <= 0 || size === this._pageSize) return;
    const firstItemIndex = (this._currentPage - 1) * this._pageSize;
    const page = pageForFirstItem(firstItemIndex, size);
    ctx.pagination.setPageSize(size);
    ctx.pagination.setCurrentPageNumber(page);
    // `setFilter` loads; `updateFilter` does not. A page change only loads when the skip moves, and from 17.7.0/18.2.0
    // on not even then when the filter already has that skip (page 1, or a first item aligned to the new size).
    // Umbraco debounces the load, so this and the page change's own `setFilter({ skip })` make one request.
    ctx.setFilter({ take: size, skip: (page - 1) * size });
    this._pageSize = size;
    const alias = ctx.manifest?.alias;
    if (this.#userUnique && alias) {
      writePageSize(localStorage, pageSizeKey(this.#userUnique, alias, this.#parentUnique), size);
    }
  }

  #submitGoTo() {
    const result = parseGoTo(this.#goToValue, this._totalPages);
    if (!result.ok) {
      this._goToError = result.reason;
      return;
    }
    this._goToError = undefined;
    this.#goToPage(result.page);
  }

  #focusGoTo() {
    this.shadowRoot?.querySelector<HTMLElement>("uui-input")?.focus();
  }

  #onKeydown(e: KeyboardEvent) {
    if (!this.isConnected || this.offsetParent === null || !this.collectionContext) return;
    // No bar drawn (a single page at the configured size): the keys are not ours to swallow.
    if (!shouldRender(this._totalPages, this._pageSize, this.#configuredSize)) return;
    const path = e.composedPath();
    if (isModalEvent(path, document)) return; // a modal is open over the list: its keys are not ours
    const target = path[0] ?? e.target;
    const action = shortcutFromEvent(e, isEditableElement(target));
    if (!action) return;
    e.preventDefault();
    switch (action) {
      case "prev": return this.#step(-1);
      case "next": return this.#step(1);
      case "back10": return this.#step(-10);
      case "forward10": return this.#step(10);
      case "goTo": return this.#focusGoTo();
    }
  }

  // ---- rendering ----

  // `localize.term` is typed against Umbraco's own keys; ours are registered at runtime.
  #t(key: string, ...args: unknown[]): string {
    return (this.localize as unknown as { term(k: string, ...a: unknown[]): string }).term(key, ...args);
  }

  #n(value: number): string {
    return this.localize.number(value);
  }

  override render() {
    try {
      return this.#renderBar();
    } catch (error) {
      warnOnce("the navigator bar failed; using a plain pager", error);
      return this.#renderFallback();
    }
  }

  /** Minimal pager used when the bar itself throws, so the paging area never goes blank. */
  #renderFallback() {
    const pagination = this.collectionContext?.pagination;
    if (!pagination) return nothing;
    return html`<uui-pagination
      .current=${this._currentPage}
      .total=${this._totalPages}
      @change=${(e: Event) => pagination.setCurrentPageNumber((e.target as unknown as { current: number }).current)}></uui-pagination>`;
  }

  #pageButton(label: string, text: string, target: number, disabled: boolean) {
    return html`<uui-button
      compact
      look="outline"
      label=${label}
      title=${label}
      ?disabled=${disabled}
      @click=${() => this.#goToPage(target)}>${text}</uui-button>`;
  }

  #stepButton(delta: number) {
    if (!stepAvailable(this._totalPages, delta)) return nothing;
    const abs = Math.abs(delta);
    const label = this.#t(delta < 0 ? "ddListNavigator_stepBack" : "ddListNavigator_stepForward", abs);
    return html`<uui-button compact look="outline" label=${label} title=${label} @click=${() => this.#step(delta)}
      >${delta < 0 ? "−" : "+"}${abs}</uui-button
    >`;
  }

  #renderJumpBar() {
    const kind = listKindOf(this.collectionContext?.manifest?.alias);
    const mode = jumpMode(kind, this._filter.orderBy);
    // A document list needs its parent; media can be listed at the root.
    if (!mode || (kind === "content" && !this.#parentUnique) || (kind !== "content" && kind !== "media")) return nothing;
    return html`<list-navigator-jump-bar
      .kind=${kind}
      .mode=${mode}
      .parentUnique=${this.#parentUnique}
      .pageSize=${this._pageSize}
      .filter=${this._filter}
      .goToPage=${(page: number) => this.#goToPage(page)}></list-navigator-jump-bar>`;
  }

  #renderBar() {
    if (!this.collectionContext || !shouldRender(this._totalPages, this._pageSize, this.#configuredSize)) return nothing;

    const { from, to } = itemRange(this._currentPage, this._pageSize, this._totalItems);
    const first = this._currentPage <= 1;
    const last = this._currentPage >= this._totalPages;
    const options = pageSizeOptions(this.#configuredSize || this._pageSize).map((size) => ({
      name: this.#n(size),
      value: String(size),
      selected: size === this._pageSize,
    }));
    const errorText =
      this._goToError === "notANumber"
        ? this.#t("ddListNavigator_goToNotANumber")
        : this._goToError === "outOfRange"
          ? this.#t("ddListNavigator_goToOutOfRange", this.#n(this._totalPages))
          : "";

    return html`
      <div class="top">
        <span class="range" aria-live="polite">${this.#t("ddListNavigator_range", this.#n(from), this.#n(to), this.#n(this._totalItems))}</span>
        <label class="size">
          <span>${this.#t("ddListNavigator_pageSize")}</span>
          <uui-select
            label=${this.#t("ddListNavigator_pageSize")}
            .options=${options}
            @change=${(e: Event) => this.#changePageSize(Number((e.target as unknown as { value: string }).value))}></uui-select>
        </label>
      </div>
      ${this.#renderJumpBar()}
      <div class="paging">
        <div class="buttons">
          ${this.#pageButton(this.#t("ddListNavigator_first"), "«", 1, first)}
          ${this.#pageButton(this.#t("ddListNavigator_previous"), "‹", this._currentPage - 1, first)}
          ${this.#stepButton(-STEPS[0])}${this.#stepButton(-STEPS[1])}
          ${visiblePages(this._currentPage, this._totalPages).map((page) =>
            page === this._currentPage
              ? html`<uui-button compact look="primary" color="default" aria-current="page" label=${this.#t("ddListNavigator_page", this.#n(page))}
                  >${this.#n(page)}</uui-button
                >`
              : html`<uui-button compact look="outline" label=${this.#t("ddListNavigator_page", this.#n(page))} @click=${() => this.#goToPage(page)}
                  >${this.#n(page)}</uui-button
                >`,
          )}
          ${this.#stepButton(STEPS[1])}${this.#stepButton(STEPS[0])}
          ${this.#pageButton(this.#t("ddListNavigator_next"), "›", this._currentPage + 1, last)}
          ${this.#pageButton(this.#t("ddListNavigator_last"), "»", this._totalPages, last)}
        </div>
        <div class="goto">
          <uui-input
            label=${errorText ? `${this.#t("ddListNavigator_goTo")}: ${errorText}` : this.#t("ddListNavigator_goTo")}
            placeholder=${this.#t("ddListNavigator_goTo")}
            inputmode="numeric"
            @input=${(e: Event) => {
              this.#goToValue = (e.target as unknown as { value: string }).value;
              this._goToError = undefined;
            }}
            @keydown=${(e: KeyboardEvent) => {
              if (e.key === "Enter") this.#submitGoTo();
            }}></uui-input>
          <uui-button look="secondary" label=${this.#t("ddListNavigator_goToButton")} @click=${() => this.#submitGoTo()}
            >${this.#t("ddListNavigator_goToButton")}</uui-button
          >
        </div>
      </div>
      ${errorText ? html`<div class="error" role="alert">${errorText}</div>` : nothing}
      <div class="hint">${this.#t("ddListNavigator_shortcuts")}</div>
    `;
  }

  static override styles = [
    css`
      :host {
        display: flex;
        flex-direction: column;
        gap: var(--uui-size-space-3);
        margin-top: var(--uui-size-layout-1);
        color: var(--uui-color-text);
      }
      .top,
      .paging {
        display: flex;
        flex-wrap: wrap;
        align-items: center;
        justify-content: space-between;
        gap: var(--uui-size-space-4);
      }
      .size {
        display: flex;
        align-items: center;
        gap: var(--uui-size-space-3);
      }
      .buttons,
      .goto {
        display: flex;
        flex-wrap: wrap;
        align-items: center;
        gap: var(--uui-size-space-1);
      }
      .goto uui-input {
        width: 9em;
      }
      .error {
        color: var(--uui-color-danger);
        font-size: var(--uui-type-small-size);
      }
      .hint {
        color: var(--uui-color-text-alt);
        font-size: var(--uui-type-small-size);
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
