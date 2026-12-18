export const manifests: Array<UmbExtensionManifest> = [
  {
    name: "Dynamic Dave Umbraco List Navigator Entrypoint",
    alias: "DynamicDave.Umbraco.ListNavigator.Entrypoint",
    type: "backofficeEntryPoint",
    js: () => import("./entrypoint.js"),
  },
];
