using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using BuildingBlocks.Pdf;
using BuildingBlocks.Pdf.Exceptions;
using BuildingBlocks.Pdf.Interfaces;
using BuildingBlocks.Pdf.Models;
using BuildingBlocks.Testing.Integration.Containers;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Xunit;

namespace BuildingBlocks.Integration.Tests.Pdf;

/// <summary>
/// Exercises <see cref="IPdfGenerator"/> and <see cref="IHtmlComponentRenderer"/> for real,
/// against Gotenberg running in a container (needs Docker).
/// </summary>
public sealed partial class PdfTests : IClassFixture<GotenbergFixture>, IDisposable
{
    private const string Html = "<html><body><h1>Zażółć gęślą jaźń</h1></body></html>";

    private readonly GotenbergFixture _fixture;
    private readonly ServiceProvider _services;

    public PdfTests(GotenbergFixture fixture)
    {
        _fixture = fixture;
        _services = fixture.CreateServices();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private IPdfGenerator Generator => _services.GetRequiredService<IPdfGenerator>();

    public void Dispose() => _services.Dispose();

    [GeneratedRegex(@"/MediaBox\s*\[\s*0\s+0\s+(?<width>[\d.]+)\s+(?<height>[\d.]+)\s*\]")]
    private static partial Regex MediaBoxPattern();

    [GeneratedRegex(@"/Type\s*/Page(?![s\w])")]
    private static partial Regex PagePattern();

    /// <summary>
    /// Page size in points, read from the first page of the PDF.
    /// </summary>
    private static (double Width, double Height) PageSize(byte[] pdf)
    {
        var match = MediaBoxPattern().Match(Encoding.Latin1.GetString(pdf));
        Assert.True(match.Success, "The PDF has no readable page size.");

        return (
            double.Parse(match.Groups["width"].Value, CultureInfo.InvariantCulture),
            double.Parse(match.Groups["height"].Value, CultureInfo.InvariantCulture));
    }

    private static int PageCount(byte[] pdf) => PagePattern().Matches(Encoding.Latin1.GetString(pdf)).Count;

    // IPdfGenerator.GenerateAsync

    [Fact]
    public async Task Generate_returns_a_pdf()
    {
        var pdf = await Generator.GenerateAsync(new PdfSource(Html), Ct);

        Assert.StartsWith("%PDF-", Encoding.Latin1.GetString(pdf, 0, 5));
        Assert.True(pdf.Length > 1000);
    }

    [Fact]
    public async Task Generate_uses_a_portrait_a4_page_by_default()
    {
        var (width, height) = PageSize(await Generator.GenerateAsync(new PdfSource(Html), Ct));

        Assert.InRange(width, 590, 600);
        Assert.InRange(height, 838, 846);
    }

    [Fact]
    public async Task Generate_turns_the_page_to_landscape()
    {
        var source = new PdfSource(Html) { Page = new PdfPageOptions { Landscape = true } };

        var (width, height) = PageSize(await Generator.GenerateAsync(source, Ct));

        Assert.InRange(width, 838, 846);
        Assert.InRange(height, 590, 600);
    }

    [Fact]
    public async Task Generate_uses_the_requested_paper_size()
    {
        var source = new PdfSource(Html) { Page = new PdfPageOptions { Size = PdfPaperSize.A3 } };

        var (width, height) = PageSize(await Generator.GenerateAsync(source, Ct));

        Assert.InRange(width, 838, 846);
        Assert.InRange(height, 1186, 1196);
    }

    [Fact]
    public async Task Generate_makes_assets_available_to_the_html_by_name()
    {
        const string tall = "<html><head><link rel=\"stylesheet\" href=\"tall.css\"></head><body><div>x</div></body></html>";
        var css = new PdfAsset("tall.css", Encoding.UTF8.GetBytes("div { height: 1000mm; }"));

        var withoutAsset = await Generator.GenerateAsync(new PdfSource(tall), Ct);
        var withAsset = await Generator.GenerateAsync(new PdfSource(tall) { Assets = [css] }, Ct);

        // Only the stylesheet makes the page taller than one sheet.
        Assert.Equal(1, PageCount(withoutAsset));
        Assert.True(PageCount(withAsset) > 1);
    }

    [Fact]
    public async Task Generate_accepts_a_header_and_a_footer()
    {
        var source = new PdfSource(Html)
        {
            HeaderHtml = "<html><body><p style=\"font-size:8px\">Nagłówek</p></body></html>",
            FooterHtml = "<html><body><p style=\"font-size:8px\">Strona <span class=\"pageNumber\"></span></p></body></html>"
        };

        var pdf = await Generator.GenerateAsync(source, Ct);

        Assert.StartsWith("%PDF-", Encoding.Latin1.GetString(pdf, 0, 5));
    }

    [Fact]
    public async Task Generate_rejects_an_empty_html()
        => await Assert.ThrowsAsync<ArgumentException>(() => Generator.GenerateAsync(new PdfSource(" "), Ct));

    [Fact]
    public async Task Generate_surfaces_an_unreachable_service_as_a_pdf_generation_exception()
    {
        await using var services = _fixture.CreateServices(new Uri("http://127.0.0.1:1"));
        var generator = services.GetRequiredService<IPdfGenerator>();

        await Assert.ThrowsAsync<PdfGenerationException>(() => generator.GenerateAsync(new PdfSource(Html), Ct));
    }

    // PdfModule

    private static ServiceProvider BuildModule(Dictionary<string, string?> settings)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(configuration);

        new PdfModule().AddServices(services, configuration);

        return services.BuildServiceProvider();
    }

    [Fact]
    public async Task Module_starts_without_any_pdf_settings_and_has_no_health_check()
    {
        await using var provider = BuildModule([]);

        await new PdfModule().InitializeAsync(provider, Ct);

        var health = provider.GetService<IOptions<HealthCheckServiceOptions>>();
        Assert.True(health is null || health.Value.Registrations.All(x => x.Name != "gotenberg"));
    }

    [Fact]
    public async Task Module_rejects_an_invalid_service_address_on_startup()
    {
        await using var provider = BuildModule(new() { ["Gotenberg:ServiceUrl"] = "not-a-url" });

        await Assert.ThrowsAsync<OptionsValidationException>(() => new PdfModule().InitializeAsync(provider, Ct));
    }

    [Fact]
    public async Task Module_registers_its_health_check_once_it_is_configured()
    {
        await using var provider = BuildModule(new() { ["Gotenberg:ServiceUrl"] = "http://localhost:3100" });

        var health = provider.GetRequiredService<IOptions<HealthCheckServiceOptions>>();
        Assert.Contains(health.Value.Registrations, x => x.Name == "gotenberg");
    }

    // IHtmlComponentRenderer.RenderAsync

    [Fact]
    public async Task Render_writes_the_component_with_its_parameters()
    {
        using var scope = _services.CreateScope();
        var renderer = scope.ServiceProvider.GetRequiredService<IHtmlComponentRenderer>();

        var html = await renderer.RenderAsync<GreetingComponent>(
            new Dictionary<string, object?> { [nameof(GreetingComponent.Name)] = "Janina" },
            Ct);

        Assert.Contains("<p>Witaj, Janina</p>", html);
    }

    [Fact]
    public async Task Render_encodes_values_so_user_data_cannot_inject_markup()
    {
        using var scope = _services.CreateScope();
        var renderer = scope.ServiceProvider.GetRequiredService<IHtmlComponentRenderer>();

        var html = await renderer.RenderAsync<GreetingComponent>(
            new Dictionary<string, object?> { [nameof(GreetingComponent.Name)] = "<img src=\"http://internal/x\">" },
            Ct);

        Assert.DoesNotContain("<img", html);
        Assert.Contains("&lt;img", html);
    }

    [Fact]
    public async Task Render_formats_numbers_and_dates_the_polish_way()
    {
        using var scope = _services.CreateScope();
        var renderer = scope.ServiceProvider.GetRequiredService<IHtmlComponentRenderer>();

        var html = await renderer.RenderAsync<GreetingComponent>(
            new Dictionary<string, object?>
            {
                [nameof(GreetingComponent.Name)] = "x",
                [nameof(GreetingComponent.Amount)] = 1234.5m,
                [nameof(GreetingComponent.Date)] = new DateOnly(2026, 10, 20)
            },
            Ct);

        Assert.Contains("1&#xA0;234,50", html);
        Assert.Contains("20.10.2026", html);
    }

    [Fact]
    public async Task Render_output_can_be_turned_into_a_pdf()
    {
        using var scope = _services.CreateScope();
        var renderer = scope.ServiceProvider.GetRequiredService<IHtmlComponentRenderer>();

        var html = await renderer.RenderAsync<GreetingComponent>(
            new Dictionary<string, object?> { [nameof(GreetingComponent.Name)] = "Zażółć" },
            Ct);
        var pdf = await Generator.GenerateAsync(new PdfSource(html), Ct);

        Assert.StartsWith("%PDF-", Encoding.Latin1.GetString(pdf, 0, 5));
    }

    /// <summary>
    /// A component written in code, so the test project does not need the Razor SDK.
    /// </summary>
    private sealed class GreetingComponent : ComponentBase
    {
        [Parameter]
        public string Name { get; set; } = "";

        [Parameter]
        public decimal Amount { get; set; }

        [Parameter]
        public DateOnly Date { get; set; }

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenElement(0, "p");
            builder.AddContent(1, $"Witaj, {Name}");
            builder.CloseElement();

            builder.OpenElement(2, "span");
            builder.AddContent(3, Amount.ToString("N2", CultureInfo.CurrentCulture));
            builder.CloseElement();

            builder.OpenElement(4, "span");
            builder.AddContent(5, Date.ToString("d", CultureInfo.CurrentCulture));
            builder.CloseElement();
        }
    }
}
