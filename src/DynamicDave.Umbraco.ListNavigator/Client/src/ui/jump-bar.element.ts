import { css, customElement, html, nothing, property, state, type PropertyValues } from "@umbraco-cms/backoffice/external/lit";
import { UmbLitElement } from "@umbraco-cms/backoffice/lit-element";
import { ListNavigatorService } from "../api/sdk.gen.js";
import { LETTERS, buildJumpQuery, yearsBetween, type JumpFilter, type JumpMode, type JumpTarget } from "../core/jump-mode.js";
import type { ListKind } from "../core/list-kind.js";
import { warnOnce } from "../core/warn.js";

export const JUMP_BAR_TAG = "list-navigator-jump-bar";

type JumpKind = Extract<ListKind, "content" | "media">;

/**
 * The jump bar (spec §4.3): letters for a name-sorted list, a year select plus twelve months for a date-sorted
 * list. A click asks the server which page holds the target and goes there. One request at a time: a click
 * while one is in flight is ignored, and a change of list, order or filter aborts it.
 */
@customElement(JUMP_BAR_TAG)
export class ListNavigatorJumpBarElement extends UmbLitElement {
  @property({ attribute: false }) kind: JumpKind = "content";
  @property({ attribute: false }) mode: JumpMode = "letters";
  @property({ attribute: false }) parentUnique: string | null = null;
  @property({ attribute: false }) pageSize = 0;
  /** The collection's current filter (order, culture, search text). Page changes do not alter the list key. */
  @property({ attribute: false }) filter: JumpFilter = {};
  @property({ attribute: false }) goToPage: (page: number) => void = () => {};

  @state() private _busy = false;
  @state() private _failed = false;
  @state() private _hidden = false;
  @state() private _years: number[] = [];
  @state() private _year: number | undefined;

  #abort?: AbortController;
  #boundsAbort?: AbortController;
  /** Bumped on every list change; a late answer for an older list is dropped. */
  #generation = 0;

  override disconnectedCallback() {
    super.disconnectedCallback();
    this.#abort?.abort();
    this.#boundsAbort?.abort();
  }

  #listKey(): string {
    const f = this.filter;
    return JSON.stringify([this.kind, this.parentUnique, f.orderBy, f.orderDirection, f.orderCulture, f.filter, f.dataTypeId]);
  }

  override willUpdate(changed: PropertyValues<this>) {
    const listChanged = ["kind", "mode", "parentUnique", "filter"].some((p) => changed.has(p as keyof ListNavigatorJumpBarElement));
    if (!listChanged) return;
    const key = this.#listKey();
    if (key === this.#key) return;
    this.#key = key;
    this.#generation++;
    this.#abort?.abort();
    this._busy = false;
    this._failed = false;
    this._hidden = false;
    if (this.mode === "months") void this.#loadBounds();
    else this._years = [];
  }

  #key = "";

  async #loadBounds() {
    this.#boundsAbort?.abort();
    const abort = (this.#boundsAbort = new AbortController());
    const generation = this.#generation;
    try {
      const q = this.#query({ year: 1, month: 1 });
      const { pageSize: _p, year: _y, month: _m, letter: _l, ...query } = q.query as Record<string, unknown>;
      const result =
        this.kind === "media"
          ? await ListNavigatorService.boundsMedia({ query, signal: abort.signal })
          : await ListNavigatorService.boundsDocument({ path: { parentKey: this.parentUnique as string }, query, signal: abort.signal });
      if (generation !== this.#generation) return;
      if (result.response?.status === 400) {
        this._hidden = true;
        return;
      }
      const years = yearsBetween(result.data?.first ?? null, result.data?.last ?? null);
      this._years = years;
      if (years.length && (this._year === undefined || !years.includes(this._year))) this._year = years[0];
    } catch (error) {
      if (abort.signal.aborted || generation !== this.#generation) return;
      warnOnce("the year range could not be loaded", error);
    }
  }

  #query(target: JumpTarget) {
    return buildJumpQuery(this.kind, this.filter, this.parentUnique, this.pageSize, target);
  }

  async #jump(target: JumpTarget) {
    if (this._busy) return;
    const generation = this.#generation;
    const abort = (this.#abort = new AbortController());
    this._busy = true;
    this._failed = false;
    try {
      const q = this.#query(target);
      const result =
        this.kind === "media"
          ? await ListNavigatorService.jumpMedia({ query: q.query, signal: abort.signal })
          : await ListNavigatorService.jumpDocument({
              path: { parentKey: this.parentUnique as string },
              query: q.query,
              signal: abort.signal,
            });
      if (generation !== this.#generation) return;
      if (result.response?.status === 400) {
        // The server cannot jump in this list (order or target it does not accept): hide the bar, no toast.
        this._hidden = true;
        return;
      }
      const page = result.data?.pageNumber;
      if (result.error !== undefined || typeof page !== "number" || !Number.isFinite(page)) {
        this._failed = true;
        return;
      }
      this.goToPage(page);
    } catch (error) {
      if (abort.signal.aborted || generation !== this.#generation) return;
      warnOnce("a jump failed", error);
      this._failed = true;
    } finally {
      if (generation === this.#generation) this._busy = false;
    }
  }

  // `localize.term` is typed against Umbraco's own keys; ours are registered at runtime.
  #t(key: string, ...args: unknown[]): string {
    return (this.localize as unknown as { term(k: string, ...a: unknown[]): string }).term(key, ...args);
  }

  #monthName(month: number): string {
    const lang = (this.localize as unknown as { lang?: () => string }).lang?.() || undefined;
    try {
      return new Date(Date.UTC(2000, month - 1, 1)).toLocaleString(lang, { month: "short", timeZone: "UTC" });
    } catch {
      return new Date(Date.UTC(2000, month - 1, 1)).toLocaleString(undefined, { month: "short", timeZone: "UTC" });
    }
  }

  override render() {
    if (this._hidden) return nothing;
    return html`
      <div class="jump" role="group" aria-label=${this.#t("ddListNavigator_jumpTo")} aria-busy=${this._busy ? "true" : "false"}>
        <span class="label">${this.#t("ddListNavigator_jumpTo")}</span>
        ${this.mode === "letters" ? this.#renderLetters() : this.#renderMonths()}
        ${this._busy ? html`<uui-loader-circle class="busy" aria-label=${this.#t("ddListNavigator_jumping")}></uui-loader-circle>` : nothing}
        ${this._failed ? html`<span class="error" role="alert">${this.#t("ddListNavigator_jumpFailed")}</span>` : nothing}
      </div>
    `;
  }

  #renderLetters() {
    return html`<div class="items">
      ${LETTERS.map(
        (letter) =>
          html`<uui-button compact look="outline" label=${letter} title=${letter} ?disabled=${this._busy} @click=${() => this.#jump({ letter })}
            >${letter}</uui-button
          >`,
      )}
    </div>`;
  }

  #renderMonths() {
    const year = this._year;
    const options = this._years.map((y) => ({ name: String(y), value: String(y), selected: y === year }));
    return html`
      <uui-select
        label=${this.#t("ddListNavigator_year")}
        .options=${options}
        ?disabled=${this._busy || !options.length}
        @change=${(e: Event) => (this._year = Number((e.target as unknown as { value: string }).value))}></uui-select>
      <div class="items">
        ${Array.from({ length: 12 }, (_, i) => i + 1).map((month) => {
          const name = this.#monthName(month);
          return html`<uui-button
            compact
            look="outline"
            label=${name}
            title=${name}
            ?disabled=${this._busy || year === undefined}
            @click=${() => year !== undefined && this.#jump({ year, month })}
            >${name}</uui-button
          >`;
        })}
      </div>
    `;
  }

  static override styles = [
    css`
      :host {
        display: block;
      }
      .jump {
        display: flex;
        flex-wrap: wrap;
        align-items: center;
        gap: var(--uui-size-space-3);
      }
      .label {
        color: var(--uui-color-text-alt);
        font-size: var(--uui-type-small-size);
      }
      .items {
        display: flex;
        flex-wrap: wrap;
        gap: var(--uui-size-space-1);
      }
      .busy {
        font-size: var(--uui-size-6);
      }
      .error {
        color: var(--uui-color-danger);
        font-size: var(--uui-type-small-size);
      }
    `,
  ];
}

export default ListNavigatorJumpBarElement;

declare global {
  interface HTMLElementTagNameMap {
    "list-navigator-jump-bar": ListNavigatorJumpBarElement;
  }
}
