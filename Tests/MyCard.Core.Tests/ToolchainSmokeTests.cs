using CsCheck;
using Xunit;

namespace MyCard.Core.Tests
{
    /// <summary>
    /// Scaffolding tests for task 1.2: verify the xUnit host and the CsCheck
    /// property-based runner both execute in this project. These are not
    /// Correctness Property tests; the 44 numbered property tests are added
    /// alongside the features they cover.
    /// </summary>
    public class ToolchainSmokeTests
    {
        [Fact]
        public void XUnit_Host_Runs()
        {
            Assert.True(true);
        }

        [Fact]
        public void CsCheck_Runner_Samples_Generators()
        {
            // Sampling over a generator, with the 100-iteration baseline the design mandates.
            Gen.Int[0, 1000].Sample(i => i >= 0 && i <= 1000, iter: 100);
        }
    }
}
