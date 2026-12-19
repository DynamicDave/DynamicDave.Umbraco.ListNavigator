# DynamicDave.Umbraco.ListNavigator

Replaces the paging bar of Umbraco's backoffice list views. Umbraco's own bar only has first, previous, next and last, with a fixed page size. On a list with thousands of items that makes it hard to see where you are or to get anywhere. List Navigator adds:

- **A count**: "43,201–43,250 of 86,437".
- **Page numbers**: first, previous, two neighbours on each side of the current page, next and last.
- **Jumps**: back and forward 10 and 100 pages (shown only when that many pages exist).
- **Go to page**: type a page number and press Enter.
- **Page size**: 25, 50, 100, 250 or 500 items per page, remembered per user and per list.
- **Keyboard shortcuts** to step through pages.
- **The page is kept** after a browser reload.
- **A jump bar** for content and media lists: A–Z when sorted by name, year and month when sorted by date.

![The List Navigator bar](https://raw.githubusercontent.com/DynamicDave/DynamicDave.Umbraco.ListNavigator/main/docs/screenshots/list-navigator-bar.png)

The package changes nothing in your content and writes nothing to the database. It stores the page size and current page in the editor's browser only.

## Install

    dotnet add package DynamicDave.Umbraco.ListNavigator

Supported Umbraco versions, one package line per Umbraco major:

| Umbraco | .NET | Package version |
| --- | --- | --- |
| 19 | net11.0 | 19.x |
| 17 and 18 | net10.0 | 18.0.x |

The backoffice UI is available in English and Dutch. There is nothing to configure: after installing, the new bar appears in every supported list.

## Where it applies

List Navigator replaces the paging bar in every collection list that uses Umbraco's standard bar:

| List | New bar | Jump bar |
| --- | --- | --- |
| Content (list view on a document) | Yes | Yes |
| Media (folders) | Yes | Yes |
| Members | Yes | No, use the search box |
| Users | Yes | No |
| Other lists (Data Types, Dictionary, Webhooks, recycle bins, the Elements library, third-party lists that use Umbraco's bar) | Yes | No |

Where it does **not** apply, on purpose:

- **Pickers and modals.** Anything that opens in a dialog, such as the user picker, keeps Umbraco's bar and Umbraco's page size.
- **Screens with their own paging**: log viewer, redirect management, audit log, relations, search screens, trees, and third-party screens such as Umbraco Commerce.
- Umbraco's tables, grids, columns, filters and bulk actions. Only the paging bar is replaced.

## Configuration

Settings live in the `DynamicDave:ListNavigator` section. Each boolean switches the navigator on or off for one kind of list; all default to `true`. A switched-off kind shows Umbraco's standard bar.

```json
{
  "DynamicDave": {
    "ListNavigator": {
      "Content": true,
      "Media": true,
      "Members": true,
      "Users": true,
      "Other": true
    }
  }
}
```

`Other` covers every list that is not content, media, members or users.

## The bar

- **Page size**: the choices are 25, 50, 100, 250 and 500, plus the size configured on the list's data type if it is not one of those. The choice is remembered per user, per list, in that browser. When you change it, the first item you were looking at stays on screen.
- **Everything fits on one page**: with the list's own page size the bar is hidden, like Umbraco's. If you chose a different size (for example 500 with 320 items), the page-size choice stays visible so you can go back.
- **Go to page**: a number from 1 to the last page. Anything else shows a short message.
- **Page after reload**: the current page is kept for the browser tab, so a reload (F5) returns to the same page. If items were deleted in the meantime and the page no longer exists, you land on the last page.

## Keyboard shortcuts

They work when focus is not in a text field, and without Ctrl, Alt or Cmd, so they never clash with browser shortcuts.

| Key | Action |
| --- | --- |
| `[` | Previous page |
| `]` | Next page |
| `{` | Back 10 pages |
| `}` | Forward 10 pages |
| `g` | Go to the page field |

A reminder of the shortcuts is shown under the bar.

## Jump bar

![The jump bar](https://raw.githubusercontent.com/DynamicDave/DynamicDave.Umbraco.ListNavigator/main/docs/screenshots/jump-bar.png)

For content and media lists, a jump bar shows above the pages:

- **Sorted by name**: the letters A–Z and `#`. Click a letter to go to the page where the first item starting with that letter is. A letter without items takes you to the next item in the list's order. `#` is for names that start with a digit, a symbol, or nothing. Accents and case are ignored, so `éclair` is under E, and a few letters are filed with the letter they are written with: `Æ` under A, `Ø` and `Œ` under O, `ß` under S, `Ł` under L, `Đ`/`Ð` under D, `Þ` under T.
- **Sorted by create date or update date**: a year choice and the twelve months. The years come from the first and last item of the list. Dates only work when that date is a column in the list view's configuration (the same restriction Umbraco puts on sorting). Months and years are counted in UTC, the way Umbraco stores the dates; the backoffice shows them in your local time. An item created in the first hours of a month in a time zone ahead of UTC (for example 00:30 on 1 March in Amsterdam, 23:30 on 28 February in UTC) counts toward the previous month, so at a month boundary the jump can land one page early or late.
- **Any other sort** (sort order, a custom property): no jump bar.

A jump respects what you see: the search filter you typed, the sort direction, the culture and your permissions. In descending order, "M" lands on the first M seen from the top.

It is fast. Without a search filter, the package reads the names or dates of the list's children in one ordered database query and finds the page from that, in the same order Umbraco sorts the list. On a list of 100,000 children that takes a fraction of a second on SQL Server and on SQLite.

With a search filter, Umbraco 19 filters the list through its search index (whole words and word beginnings, not any part of a name) and the list shows the index's order. The jump asks Umbraco's search service for the same list, so it lands where the list shows the item. This costs more than the database query: about half a second for a filter that matches 10,000 items. Two things about the index's list show in the jump too: a list sorted on a date is not sorted on that date when it is filtered (the jump then goes to the first item of the month as the list shows it, or to the item nearest to the month), and the index returns at most 10,000 matches, so items after the first 10,000 cannot be shown or jumped to.

The database (and, with a filter, the search index) sorts text by its own rules, which do not always put the letters in A–Z order (a Danish collation puts Æ, Ø and Å after Z; on SQLite and in the search index lowercase names can follow the uppercase ones). A letter jump therefore goes to the first item of that letter in the list's own order, wherever it was sorted to. Only a letter without items lands next to where it would be.

## Supported versions

The package line for Umbraco 19 is 19.x (net11.0, Umbraco 19.0.0 up to but not including 20). The line for Umbraco 17 and 18 is 18.0.x (net10.0, Umbraco 17.0.0 up to but not including 19).

Umbraco keeps the page you were on when you open an item and come back to the list only from 17.7.0 and 18.2.0 onward. On older versions (17.0–17.6 and 18.0–18.1) List Navigator restores the page itself, so returning from an item and reloading the browser both work everywhere.

## Fallback

List Navigator is built on Umbraco's own list views, which have no official extension point for the paging bar. It therefore checks that Umbraco's internals look the way it expects before it does anything. If they do not (for example after an Umbraco update), or if anything inside the new bar throws, that list simply shows Umbraco's standard bar and nothing else breaks. One warning, prefixed `[ListNavigator]`, is written to the browser console per session.

## Later

Not in this version:

- The page in the URL, so a link goes straight to page 865.
- Highlighting the item you opened last when you return to the list.
- Highlighting the item a jump landed on.
- A jump bar for sorting on custom properties.
- A page size that follows the user to another browser.

## License

MIT
