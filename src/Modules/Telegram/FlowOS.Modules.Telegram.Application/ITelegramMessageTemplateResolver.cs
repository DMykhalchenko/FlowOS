// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Telegram.Application;

public interface ITelegramMessageTemplateResolver
{
    // Returns null when templateKey isn't a known Telegram template — callers must treat that as a
    // failure, never send the raw key string to an end user.
    string? Resolve(string templateKey, string locale, IReadOnlyDictionary<string, string>? parameters = null);
}
