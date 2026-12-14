// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.DeveloperPlatform.Domain.Apps;

// Private stores no studio: a platform-owned type carries no tenant (DEC-114). Which studio may install a private
// app is the installation's question.
public enum AppVisibility
{
    Private = 0,
    Public = 1,
}
