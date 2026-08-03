using CsCheck;
using MyCard.ServerLogic;
using Xunit;

namespace MyCard.ServerLogic.Tests
{
    /// <summary>
    /// Scaffolding tests for task 1.2: verify the xUnit host, the CsCheck runner,
    /// and the project reference to MyCard.ServerLogic all resolve.
    /// </summary>
    public class ToolchainSmokeTests
    {
        [Fact]
        public void ServerLogic_Assembly_Is_Referenced()
        {
            Assert.Equal(
                ServerLogicAssemblyMarker.AssemblyName,
                typeof(ServerLogicAssemblyMarker).Assembly.GetName().Name);
        }

        [Fact]
        public void CsCheck_Runner_Samples_Generators()
        {
            Gen.Int[0, 1000].Sample(i => i >= 0 && i <= 1000, iter: 100);
        }
    }
}
