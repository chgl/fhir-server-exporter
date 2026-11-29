using AwesomeAssertions;
using FakeItEasy;
using FhirServerExporter;
using Hl7.Fhir.Model;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;

public class FhirExporterTests
{
    [Fact]
    public void Construct_WithCorrectConfig_ShouldSucceed()
    {
        var appConfig = new AppConfig { FhirServerUrl = new Uri("http://localhost:8082/fhir") };

        var sut = new FhirExporter(
            A.Fake<ILogger<FhirExporter>>(),
            Options.Create(appConfig),
            A.Fake<IFhirResourceCounter>()
        );

        sut.Should().NotBeNull();
    }

    [Fact]
    public void Construct_WithInvalidIncludedResource_ShouldThrow()
    {
        var appConfig = new AppConfig { IncludedResources = "Patient,NotAResource" };

        var act = () =>
            new FhirExporter(
                A.Fake<ILogger<FhirExporter>>(),
                Options.Create(appConfig),
                A.Fake<IFhirResourceCounter>()
            );

        act.Should().Throw<InvalidOperationException>().WithMessage("*NotAResource*");
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", "")]
    [InlineData("  ", " , ")]
    public void GetResourceTypesToCount_WithNothingSet_ShouldReturnAllSupportedResources(
        string? included,
        string? excluded
    )
    {
        var result = FhirExporter.GetResourceTypesToCount(included, excluded);

        result.Should().HaveCount(ModelInfo.SupportedResources.Count);
    }

    [Fact]
    public void GetResourceTypesToCount_WithIncludedResources_ShouldTrimAndIgnoreCase()
    {
        var result = FhirExporter.GetResourceTypesToCount(
            " Patient , condition,, Observation ",
            null
        );

        result
            .Should()
            .Equal(ResourceType.Patient, ResourceType.Condition, ResourceType.Observation);
    }

    [Fact]
    public void GetResourceTypesToCount_WithExcludedResources_ShouldRemoveThem()
    {
        var result = FhirExporter.GetResourceTypesToCount(null, "Binary, substancespecification");

        result.Should().NotContain([ResourceType.Binary, ResourceType.SubstanceSpecification]);
        result.Should().HaveCount(ModelInfo.SupportedResources.Count - 2);
    }

    [Fact]
    public void GetResourceTypesToCount_WithIncludedAndExcluded_ShouldApplyBoth()
    {
        var result = FhirExporter.GetResourceTypesToCount(
            "Patient,Condition,Encounter",
            "condition"
        );

        result.Should().Equal(ResourceType.Patient, ResourceType.Encounter);
    }
}
