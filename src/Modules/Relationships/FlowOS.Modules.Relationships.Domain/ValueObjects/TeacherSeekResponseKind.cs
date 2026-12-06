// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Relationships.Domain.ValueObjects;

// What a teacher did with a space's request (D52-X63c): «Відгукнутися» or «Не цікаво». Persisted as a STRING.
public enum TeacherSeekResponseKind
{
    Responded = 1,
    Dismissed = 2,
}
