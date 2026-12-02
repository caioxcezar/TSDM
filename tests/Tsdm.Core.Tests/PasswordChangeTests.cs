using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class PasswordChangeTests
{
    [Theory]
    [InlineData(null, null, PasswordChangeState.Empty)]
    [InlineData("", "anything", PasswordChangeState.Empty)]
    [InlineData("N3w!secret", null, PasswordChangeState.Mismatch)]
    [InlineData("N3w!secret", "n3w!secret", PasswordChangeState.Mismatch)]
    [InlineData("N3w!secret", "N3w!secret ", PasswordChangeState.Mismatch)]
    [InlineData("N3w!secret", "N3w!secret", PasswordChangeState.Ready)]
    public void C10_NewPasswordIsRequiredAndConfirmationMustMatchExactly(string? newPassword, string? confirmation,
        PasswordChangeState expected)
    {
        Assert.Equal(expected, PasswordChange.Evaluate(newPassword, confirmation));
    }
}
