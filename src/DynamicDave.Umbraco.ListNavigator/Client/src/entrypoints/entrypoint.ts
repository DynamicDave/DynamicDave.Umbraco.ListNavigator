import type {
  UmbEntryPointOnInit,
  UmbEntryPointOnUnload,
} from "@umbraco-cms/backoffice/extension-api";
import { UMB_AUTH_CONTEXT } from "@umbraco-cms/backoffice/auth";
import { UmbDefaultCollectionContext } from "@umbraco-cms/backoffice/collection";
import { UMB_CURRENT_USER_CONTEXT } from "@umbraco-cms/backoffice/current-user";
import type { UmbElement } from "@umbraco-cms/backoffice/element-api";
import { client } from "../api/client.gen.js";
import { ListNavigatorService } from "../api/sdk.gen.js";
import type { Settings } from "../core/list-kind.js";
import { isFallbackForced } from "../core/shape.js";
import { warnOnce } from "../core/warn.js";
import { installConfigPatch, uninstallConfigPatch } from "../patch/config-patch.js";
import { installPaginationPatch, uninstallPaginationPatch } from "../patch/pagination-patch.js";
import { LIST_NAVIGATOR_BAR_TAG } from "../ui/list-navigator-bar.element.js";

const PAGINATION_TAG = "umb-collection-pagination";
const ALL_ON: Settings = { content: true, media: true, members: true, users: true, other: true };

/** Settings from the server; every kind counts as on until they have arrived. */
let settings: Settings | undefined;
let settingsRequest: Promise<Settings> | undefined;

/** What this entry point has patched, so `onUnload` can put Umbraco's originals back. */
let initialised = false;
/** Bumped by `onUnload`, so an install that was still waiting for the paging element is dropped. */
let generation = 0;
let configCtor: unknown;
let paginationCtor: { prototype: { render(): unknown } } | undefined;

// load up the manifests here
export const onInit: UmbEntryPointOnInit = async (host, _extensionRegistry) => {
  // Wire the generated API client into the backoffice auth context.
  // configureClient() sets baseUrl + credentials, attaches the auth callback
  // (cookie-based, with automatic token refresh) and binds the default
  // response interceptors (401 retry, error notifications, etc.).
  // The framework awaits onInit, so resolving the context here ensures the
  // client is fully configured before any element in this extension can use it.
  const authContext = await host.getContext(UMB_AUTH_CONTEXT);
  if (!authContext) {
    console.warn("UMB_AUTH_CONTEXT not available — extension API client will not be authenticated");
    return;
  }
  // configureClient() is not available in every supported Umbraco version (it is missing in 17.0).
  // Older versions fall back to the OpenAPI configuration, which provides the same baseUrl,
  // credentials and token, without the default response interceptors.
  if (typeof authContext.configureClient === "function") {
    authContext.configureClient(client);
  } else {
    const config = authContext.getOpenApiConfiguration();
    client.setConfig({
      baseUrl: config.base ?? "",
      credentials: config.credentials ?? "same-origin",
      auth: config.token,
    });
  }

  if (initialised) return; // onInit ran before: the patches are in place, never wrap twice
  initialised = true;
  settingsRequest = fetchSettings().then((loaded) => (settings = loaded));
  // Synchronous, so it is in place before the first collection is configured.
  applyPageSizeBeforeFirstLoad(host);
  // Not awaited: the paging element is defined only once a collection is first opened, and the
  // backoffice waits for every entry point's onInit before it reports its extensions as loaded.
  void attachPagingBar();
};

function applyPageSizeBeforeFirstLoad(host: UmbElement): void {
  try {
    if (isFallbackForced(localStorage)) {
      warnOnce("collection context not recognised; the stored page size applies after the first load");
      return;
    }
    // The current user is resolved once; its unique is read when a collection is configured, as it may load later.
    let currentUser: { getUnique(): string | undefined } | undefined;
    host.consumeContext(UMB_CURRENT_USER_CONTEXT, (ctx) => {
      currentUser = ctx;
    });
    const installed = installConfigPatch(
      UmbDefaultCollectionContext,
      () => settings ?? ALL_ON,
      () => currentUser?.getUnique() ?? undefined,
      localStorage,
    );
    if (installed) configCtor = UmbDefaultCollectionContext;
    else warnOnce("collection context not recognised; the stored page size applies after the first load");
  } catch (error) {
    warnOnce("collection context not recognised; the stored page size applies after the first load", error);
  }
}

async function attachPagingBar(): Promise<void> {
  const mine = generation;
  try {
    const loaded = await (settingsRequest ?? fetchSettings());
    await customElements.whenDefined(PAGINATION_TAG);
    if (mine !== generation) return; // unloaded while waiting
    const ctor = customElements.get(PAGINATION_TAG) as unknown as { prototype: { render(): unknown } };
    if (isFallbackForced(localStorage) || !installPaginationPatch(ctor, () => loaded, LIST_NAVIGATOR_BAR_TAG)) {
      warnOnce("paging bar not recognised; using Umbraco's bar");
    } else {
      paginationCtor = ctor;
    }
  } catch (error) {
    warnOnce("paging bar not recognised; using Umbraco's bar", error);
  }
}

async function fetchSettings(): Promise<Settings> {
  try {
    const { data } = await ListNavigatorService.settings();
    if (!data) throw new Error("no settings returned");
    return {
      content: data.content !== false,
      media: data.media !== false,
      members: data.members !== false,
      users: data.users !== false,
      other: data.other !== false,
    };
  } catch (error) {
    warnOnce("settings could not be loaded; List Navigator is on for every list", error);
    return ALL_ON;
  }
}

export const onUnload: UmbEntryPointOnUnload = (_host, _extensionRegistry) => {
  generation++;
  try {
    if (paginationCtor) uninstallPaginationPatch(paginationCtor);
    if (configCtor) uninstallConfigPatch(configCtor);
  } catch (error) {
    warnOnce("could not restore Umbraco's original behaviour on unload", error);
  }
  paginationCtor = undefined;
  configCtor = undefined;
  settings = undefined;
  settingsRequest = undefined;
  initialised = false;
};
