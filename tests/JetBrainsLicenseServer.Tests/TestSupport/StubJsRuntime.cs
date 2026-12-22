using Microsoft.JSInterop;

namespace JetBrainsLicenseServer.Tests.TestSupport;

public sealed class StubJsRuntime : IJSRuntime
{
    public Func<string, object?[], object?> Handler { get; set; } = (_, _) => null;

    public List<(string Identifier, object?[] Args)> Calls { get; } = [];

    public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args)
    {
        return InvokeAsync<TValue>(identifier, CancellationToken.None, args);
    }

    public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
    {
        object?[] callArgs = args ?? [];
        Calls.Add((identifier, callArgs));
        object? result = Handler(identifier, callArgs);
        if (result is TValue typed)
        {
            return ValueTask.FromResult(typed);
        }

        if (result is null)
        {
            return ValueTask.FromResult(default(TValue)!);
        }

        throw new InvalidOperationException($"Unexpected result type {result.GetType().Name} for {typeof(TValue).Name}.");
    }
}
