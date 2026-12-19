# List Navigator

Find your way in long lists. List Navigator replaces the bare first / previous / next / last bar of Umbraco's backoffice list views with a bar that shows where you are, lets you jump to any page, and adds an A–Z / month jump bar for content and media.

## Features

- **Item count** and page numbers around the current page: "43,201–43,250 of 86,437"
- **Jumps** of 10 and 100 pages, and a **go to page** field
- **Page size** of 25, 50, 100, 250 or 500, remembered per user and per list
- **Keyboard shortcuts** to step through pages
- **The page is kept** after a browser reload, and when you come back from an item on any supported version
- **Jump bar** for content and media: A–Z when sorted by name, year and month when sorted by date. It respects your filter, sort and permissions, and is fast on lists of 100,000 items
- Works in content, media, members, users and other lists; pickers and modals are never touched
- Each kind of list can be switched off in `appsettings.json`
- Falls back to Umbraco's own bar if an Umbraco update changes its internals

## Compatibility

- Umbraco **19** (.NET 11): version 19.x
- Umbraco **17 and 18** (.NET 10): version 18.0.x
- Backoffice UI in English and Dutch
- Free and open source (MIT)

## Getting started

```
dotnet add package DynamicDave.Umbraco.ListNavigator
```

There is nothing to configure: the new bar appears in every supported list. Full documentation and configuration: [README on GitHub](https://github.com/DynamicDave/DynamicDave.Umbraco.ListNavigator/blob/main/src/DynamicDave.Umbraco.ListNavigator/README.md).
