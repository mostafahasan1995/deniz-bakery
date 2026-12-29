# deniz-bakery

Deniz (دينيز): sales, stock, staff and accounting for a bakery and sweets shop. One Windows PC runs everything: the server, the Admin app and the Cashier.

It is a copy of the gym system TitanFit with the fewest changes possible: projects, namespaces, tables and page ids keep their names (`Gym.*`), the gym parts are hidden, not deleted. What is hidden is one list: `src/Gym.Contracts/ShopParts.cs`.

Stack: .NET 10, ASP.NET Core, WPF, PostgreSQL.

- How the system works: [docs/PLAN.md](docs/PLAN.md) (written for TitanFit; the names, ports and colours of Deniz are in `installer/product.json`, `src/Gym.Contracts/Discovery.cs` and `src/Gym.UI/Themes/Colors.xaml`)
