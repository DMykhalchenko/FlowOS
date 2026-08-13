using System.Reflection;

namespace FlowOS.Tests.Architecture.Platform;

// Shared by architecture guards that need "does this method's body reference X" and have no cheaper
// way to ask — building an EF model or driving a live DI container is out of scope for a structural
// test. Used by DomainEventOutboxGuardTests (OnModelCreating → AddOutbox) and TrustLedgerGuardTests
// (any caller → AppendActEntryHandler/Command).
internal static class IlCallScanner
{
    // call/callvirt/newobj token targets referenced by the method's IL, resolved in the CALLER'S own
    // module — metadata tokens are per-module, so resolving in a different assembly's module can never
    // match and would make every guard built on this report every candidate as an offender.
    public static IEnumerable<MethodBase> ResolveCallSites(MethodBase method)
    {
        var body = method.GetMethodBody();
        if (body is null)
        {
            yield break;
        }

        var il = body.GetILAsByteArray() ?? [];
        var module = method.Module;

        for (var i = 0; i + 4 < il.Length; i++)
        {
            // 0x28 = call, 0x6F = callvirt, 0x73 = newobj — each followed by a 4-byte metadata token.
            if (il[i] is not (0x28 or 0x6F or 0x73))
            {
                continue;
            }

            var token = BitConverter.ToInt32(il, i + 1);
            MethodBase? callee;
            try
            {
                callee = module.ResolveMethod(token);
            }
            catch (ArgumentException)
            {
                continue; // not a method token — the byte happened to look like an opcode
            }

            if (callee is not null)
            {
                yield return callee;
            }
        }
    }
}
