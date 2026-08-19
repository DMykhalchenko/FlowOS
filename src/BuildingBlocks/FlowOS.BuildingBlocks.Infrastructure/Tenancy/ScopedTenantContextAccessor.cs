// SPDX-License-Identifier: Apache-2.0
using System.Collections.Immutable;
using System.Threading;
using FlowOS.BuildingBlocks.Application.Tenancy;

namespace FlowOS.BuildingBlocks.Infrastructure.Tenancy;

public sealed class ScopedTenantContextAccessor : ITenantContextAccessor
{
    private static readonly ITenantContext EmptyContext = new TenantContext(TenantScope.None);
    private readonly AsyncLocal<ImmutableStack<TenantScope>> _scopes = new();

    public ITenantContext Current
    {
        get
        {
            var scopes = _scopes.Value;
            if (scopes is null || scopes.IsEmpty)
            {
                return EmptyContext;
            }

            return new TenantContext(scopes.Peek());
        }
    }

    public IDisposable BeginScope(TenantScope scope)
    {
        var existing = _scopes.Value ?? ImmutableStack<TenantScope>.Empty;
        _scopes.Value = existing.Push(scope);

        return new ScopeHandle(this);
    }

    private void PopScope()
    {
        var existing = _scopes.Value ?? ImmutableStack<TenantScope>.Empty;
        _scopes.Value = existing.IsEmpty ? existing : existing.Pop();
    }

    private sealed class ScopeHandle : IDisposable
    {
        private readonly ScopedTenantContextAccessor _accessor;
        private bool _disposed;

        public ScopeHandle(ScopedTenantContextAccessor accessor)
        {
            _accessor = accessor;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _accessor.PopScope();
        }
    }

    private sealed record TenantContext(TenantScope Scope) : ITenantContext;
}
