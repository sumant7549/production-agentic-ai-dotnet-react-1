using NexaStore.Infrastructure.AI;

namespace NexaStore.IntegrationTests.Api;

public sealed class AgentRuntimeOptionsTests
{
    [Fact]
    public void Validate_WithMafDefault_Succeeds()
    {
        var options = new AgentRuntimeOptions();

        options.Validate();

        Assert.Equal(AgentRunTimeProviders.MicrosoftAgentFramework, options.Provider);
    }

    [Theory]
    [InlineData(AgentRunTimeProviders.Native)]
    [InlineData(AgentRunTimeProviders.MicrosoftAgentFramework)]
    [InlineData("microsoftagentframework")]
    public void Validate_WithSupportedProvider_Succeeds(string provider)
    {
        new AgentRuntimeOptions { Provider = provider }.Validate();
    }

    [Fact]
    public void Validate_WithUnknownProvider_Throws()
    {
        var options = new AgentRuntimeOptions { Provider = "Unknown" };

        var exception = Assert.Throws<InvalidOperationException>(options.Validate);

        Assert.Contains("AgentRuntime:Provider", exception.Message, StringComparison.Ordinal);
    }
}
