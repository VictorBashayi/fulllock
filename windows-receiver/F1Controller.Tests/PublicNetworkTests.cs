using F1Controller.Transport;
using Rule = F1Controller.Transport.PublicNetwork.Rule;

namespace F1Controller.Tests;

public class PublicNetworkTests
{
    private const int Private = 2, Public = 4, Udp = 17, Tcp = 6, Any = 256;

    [Fact]
    public void OnlyAPublicUdpAllowRuleLetsThePhoneIn()
    {
        Assert.False(PublicNetwork.LetsIn([]));
        Assert.False(PublicNetwork.LetsIn([new Rule(true, Private, Udp)])); // what Setup adds
        Assert.False(PublicNetwork.LetsIn([new Rule(true, Public, Tcp)]));
        Assert.True(PublicNetwork.LetsIn([new Rule(true, Private, Udp), new Rule(true, Public, Udp)]));
        Assert.True(PublicNetwork.LetsIn([new Rule(true, Private | Public, Any)]));
    }

    [Fact]
    public void ABlockRuleWins()
    {
        Assert.False(PublicNetwork.LetsIn([new Rule(true, Public, Udp), new Rule(false, Public, Udp)]));
        Assert.True(PublicNetwork.LetsIn([new Rule(true, Public, Udp), new Rule(false, Private, Udp)]));
    }

    [Fact]
    public void AskingWindowsNeverThrows() => PublicNetwork.BlocksPhone();
}
