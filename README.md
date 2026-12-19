# DynamicDave.Umbraco.ListNavigator

A better paging bar for Umbraco backoffice list views: an item count, page numbers around the current page, jumps of 10 and 100 pages, a go-to-page field, a remembered page size, keyboard shortcuts, and an A–Z / month jump bar for content and media.

![The List Navigator bar](docs/screenshots/list-navigator-bar.png)

The backoffice UI is localized in English and Dutch (`src/DynamicDave.Umbraco.ListNavigator/Client/src/localization`).

Backoffice package for Umbraco 17 and 18 (`DynamicDave.Umbraco.ListNavigator`; this is the 18.0.x line, a 19.x line follows for Umbraco 19). See [the package README](src/DynamicDave.Umbraco.ListNavigator/README.md) for what it does, configuration and limitations.

The month jump counts months in UTC (as Umbraco stores the dates), while the backoffice shows local times: near midnight at a month boundary an item can count toward the neighbouring month.

## Versions and branches

| Umbraco | Package version | Branch |
| --- | --- | --- |
| 19 | 19.x | `main` |
| 17 and 18 | 18.0.x | `umbraco-17-18` |

`main` always carries the newest Umbraco major; older lines keep their own branch for fixes.

## Tests

```
dotnet test                                    # unit and integration tests; the integration tests boot the TestSite on SQLite
dotnet test -p:TestSiteUmbracoVersion=18.4.0   # the same build, run on another Umbraco version
cd src/DynamicDave.Umbraco.ListNavigator/Client && npm test
```

The integration tests run on SQL Server when `LISTNAVIGATOR_TEST_SQLSERVER` holds a connection string to a server
(for example `Server=(localdb)\MSSQLLocalDB;Integrated Security=true;TrustServerCertificate=true`). Each run creates a
uniquely named database there and drops it afterwards.

## License

MIT, see [LICENSE](LICENSE).
