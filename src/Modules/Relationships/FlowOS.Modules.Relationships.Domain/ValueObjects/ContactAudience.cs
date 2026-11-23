// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Relationships.Domain.ValueObjects;

// D52-X7b: «Бачать викладачі» and «Бачать простори» are two switches per channel — one switch for two audiences showed «on» while teachers could not see the contact.
public enum ContactAudience
{
    Teachers = 0,
    Spaces = 1,
}
