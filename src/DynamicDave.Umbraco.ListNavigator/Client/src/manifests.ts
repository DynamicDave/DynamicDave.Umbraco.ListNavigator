export const manifests: Array<UmbExtensionManifest> = [
  {
    type: 'localization',
    alias: 'DynamicDave.ListNavigator.Localization.En',
    name: 'List Navigator English',
    weight: -100,
    meta: { culture: 'en' },
    js: () => import('./localization/en.js'),
  },
  {
    type: 'localization',
    alias: 'DynamicDave.ListNavigator.Localization.Nl',
    name: 'List Navigator Dutch',
    weight: -100,
    meta: { culture: 'nl' },
    js: () => import('./localization/nl.js'),
  },
];
