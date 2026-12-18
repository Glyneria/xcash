# Unit tests (NUnit)

This project contains NUnit unit tests for the `Money` value object. Test Explorer groups these under `PhilippineWallet.UnitTests` and `MoneyParsingTests`.

The suite covers peso and centavo parsing and formatting, invalid and boundary inputs, and negative centavo validation. SQL Server integration tests live in the separate xUnit project, `PhilippineWallet.Tests`.

Open `PhilippineWallet.slnx`, restore NuGet packages, and open **Test Explorer** to run the tests. For local SQL Server integration tests, select the solution-wide runsettings file at the repository root, `xcash-tests.runsettings`. It configures a LocalDB connection for the xUnit integration project; those tests create and delete uniquely named databases.
