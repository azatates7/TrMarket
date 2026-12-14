# Migrations

EF Core migrations are generated into this folder.

```bash
# from the solution root
dotnet ef migrations add <Name> -p src/TrMarket.Data -s src/TrMarket.Api -o Migrations
dotnet ef database update -p src/TrMarket.Data -s src/TrMarket.Api
```

TrMarket.Api is the startup project because it holds the connection string (user-secrets) and Microsoft.EntityFrameworkCore.Design.
