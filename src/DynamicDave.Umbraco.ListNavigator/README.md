# DynamicDave.Umbraco.ListNavigator

Better paging for Umbraco backoffice list views: count, go to page, page size, keyboard shortcuts and an A-Z / month jump bar.

## Configuration

Settings live in the `DynamicDave:ListNavigator` section. Each boolean switches the navigator on or off for one kind of list; all default to `true`.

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

Full documentation follows before release.
