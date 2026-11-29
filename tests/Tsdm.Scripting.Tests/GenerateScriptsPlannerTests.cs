using Tsdm.Core;
using Tsdm.Scripting;
using Xunit;

namespace Tsdm.Scripting.Tests;

/// <summary>D-36: Generate Scripts dependency ordering, DROP reversal and USE context (DLG-009 §7 rule 5).</summary>
public class GenerateScriptsPlannerTests
{
    private static GenerateScriptsPlanEntry Entry(GenerateScriptsUnitKind kind, string type, string? schema, string name) =>
        new(kind, type, schema, name, $"{type}:{schema}.{name}");

    private static readonly GenerateScriptsPlanEntry Database = Entry(GenerateScriptsUnitKind.Database, "Database", null, "Shop");
    private static readonly GenerateScriptsPlanEntry User = Entry(GenerateScriptsUnitKind.Principal, "User", null, "app");
    private static readonly GenerateScriptsPlanEntry Schema = Entry(GenerateScriptsUnitKind.Container, "Schema", null, "sales");
    private static readonly GenerateScriptsPlanEntry Customers = Entry(GenerateScriptsUnitKind.Object, "Table", "dbo", "Customers");
    private static readonly GenerateScriptsPlanEntry Orders = Entry(GenerateScriptsUnitKind.Object, "Table", "sales", "Orders");
    private static readonly GenerateScriptsPlanEntry OrdersView = Entry(GenerateScriptsUnitKind.Object, "View", "sales", "vOrders");
    private static readonly GenerateScriptsPlanEntry DdlTrigger = Entry(GenerateScriptsUnitKind.DatabaseTrigger, "DdlTrigger", null, "trDdl");
    private static readonly GenerateScriptsPlanEntry ForeignKey = Entry(GenerateScriptsUnitKind.ForeignKey, "ForeignKey", "sales", "FK_Orders_Customers");
    private static readonly GenerateScriptsPlanEntry Trigger = Entry(GenerateScriptsUnitKind.Trigger, "Trigger", "sales", "trOrders");

    [Fact]
    public void DLG009_Rule5_OrdersByTierAndKeepsDependencyOrderWithinObjects()
    {
        var ordered = GenerateScriptsPlanner.OrderForCreate(
            [Trigger, ForeignKey, Customers, Orders, OrdersView, DdlTrigger, Schema, User, Database, Customers]);

        Assert.Equal(
            [Database, User, Schema, Customers, Orders, OrdersView, DdlTrigger, ForeignKey, Trigger],
            ordered);
    }

    [Fact]
    public void DLG009_Rule5_CreateSwitchesContextFromMasterToDatabase()
    {
        var steps = GenerateScriptsPlanner.BuildSteps(
            [Database, Schema, Customers], "Shop", GenerateScriptsDropAndCreate.ScriptCreate, useDatabase: true);

        Assert.Equal(
            ["USE master", "Create Shop", "USE Shop", "Create sales", "Create Customers"],
            steps.Select(Describe).ToArray());
    }

    [Fact]
    public void DLG009_Rule5_WithoutUseDatabaseEmitsNoContextSteps()
    {
        var steps = GenerateScriptsPlanner.BuildSteps(
            [Database, Customers], "Shop", GenerateScriptsDropAndCreate.ScriptCreate, useDatabase: false);

        Assert.Equal(["Create Shop", "Create Customers"], steps.Select(Describe).ToArray());
    }

    [Fact]
    public void D36_ScriptDropReversesCreateOrder()
    {
        var steps = GenerateScriptsPlanner.BuildSteps(
            [Database, Customers, Orders, ForeignKey], "Shop", GenerateScriptsDropAndCreate.ScriptDrop, useDatabase: true);

        Assert.Equal(
            ["USE Shop", "Drop FK_Orders_Customers", "Drop Orders", "Drop Customers", "USE master", "Drop Shop"],
            steps.Select(Describe).ToArray());
    }

    [Fact]
    public void D36_ScriptDropAndCreateRunsDropPassThenCreatePass()
    {
        var steps = GenerateScriptsPlanner.BuildSteps(
            [Customers, Orders, ForeignKey], "Shop", GenerateScriptsDropAndCreate.ScriptDropAndCreate, useDatabase: false);

        Assert.Equal(
            ["Drop FK_Orders_Customers", "Drop Orders", "Drop Customers", "Create Customers", "Create Orders", "Create FK_Orders_Customers"],
            steps.Select(Describe).ToArray());
    }

    [Fact]
    public void D36_UseStatementEscapesClosingBrackets()
    {
        Assert.Equal("USE [Odd]]Name]", GenerateScriptsPlanner.UseStatement("Odd]Name"));
    }

    private static string Describe(GenerateScriptsPlanStep step) => step.Action switch
    {
        GenerateScriptsStepAction.UseDatabase => $"USE {step.ContextDatabase}",
        GenerateScriptsStepAction.Create => $"Create {step.Entry!.ObjectName}",
        _ => $"Drop {step.Entry!.ObjectName}"
    };
}
