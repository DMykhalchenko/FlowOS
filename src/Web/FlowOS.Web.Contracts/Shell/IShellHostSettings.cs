// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Shell;

// Host configuration the shell reads: whether the phone can be verified at all in this deployment. The account-key gate stands down when it cannot.
public interface IShellHostSettings
{
    bool PhoneVerificationAvailable { get; }
}
