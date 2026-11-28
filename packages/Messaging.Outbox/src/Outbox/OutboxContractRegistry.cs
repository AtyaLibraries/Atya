using System.Collections.Frozen;
using System.Text.RegularExpressions;
using Atya.Foundation.Guards;

namespace Atya.Messaging.Outbox;

/// <summary>
/// Maps stable contract names and schema versions to message types. Rows store the contract name, never a type name,
/// and resolution is a dictionary lookup: there is no <see cref="Type.GetType(string)"/> fallback. The registry is frozen
/// by its first use.
/// </summary>
public sealed partial class OutboxContractRegistry
{
    private readonly object _sync = new();
    private readonly Dictionary<(string Name, int Version), Type> _byContract = new();
    private readonly Dictionary<Type, (string Name, int Version)> _byType = new();
    private FrozenDictionary<(string Name, int Version), Type>? _frozenByContract;
    private FrozenDictionary<Type, (string Name, int Version)>? _frozenByType;

    /// <summary>
    /// Registers <typeparamref name="TMessage"/> under a contract name and schema version.
    /// </summary>
    /// <typeparam name="TMessage">The message type.</typeparam>
    /// <param name="contractName">A stable lowercase name such as <c>orders.placed</c>.</param>
    /// <param name="schemaVersion">The positive schema version.</param>
    /// <returns>The same registry.</returns>
    /// <exception cref="InvalidOperationException">The registry is frozen, the type or name/version is already registered.</exception>
    public OutboxContractRegistry Register<TMessage>(string contractName, int schemaVersion = 1)
    {
        Guard.AgainstNullOrWhiteSpace(contractName);
        Guard.AgainstZeroOrNegative(schemaVersion);
        if (!ContractNamePattern().IsMatch(contractName))
        {
            throw new ArgumentException(
                "A contract name must be lowercase letters, digits, '.', '_' or '-' and start with a letter or digit.",
                nameof(contractName));
        }

        lock (_sync)
        {
            if (_frozenByContract is not null)
            {
                throw new InvalidOperationException("The contract registry is frozen; register all contracts before first use.");
            }

            if (_byContract.ContainsKey((contractName, schemaVersion)))
            {
                throw new InvalidOperationException($"Contract '{contractName}' version {schemaVersion} is already registered.");
            }

            if (_byType.ContainsKey(typeof(TMessage)))
            {
                throw new InvalidOperationException($"Message type '{typeof(TMessage).Name}' is already registered.");
            }

            _byContract.Add((contractName, schemaVersion), typeof(TMessage));
            _byType.Add(typeof(TMessage), (contractName, schemaVersion));
        }

        return this;
    }

    /// <summary>
    /// Freezes the registry. Further registration throws. It is called implicitly by the first lookup.
    /// </summary>
    public void Freeze()
    {
        lock (_sync)
        {
            _frozenByContract ??= _byContract.ToFrozenDictionary();
            _frozenByType ??= _byType.ToFrozenDictionary();
        }
    }

    /// <summary>
    /// Resolves a stored contract name and version to a message type.
    /// </summary>
    /// <param name="contractName">The stored contract name.</param>
    /// <param name="schemaVersion">The stored schema version.</param>
    /// <param name="messageType">The message type when found.</param>
    /// <returns><see langword="true"/> when the contract is registered.</returns>
    public bool TryResolve(string contractName, int schemaVersion, out Type messageType)
    {
        Freeze();
        return _frozenByContract!.TryGetValue((contractName, schemaVersion), out messageType!);
    }

    /// <summary>
    /// Gets the contract name and schema version registered for a message type.
    /// </summary>
    /// <param name="messageType">The message type.</param>
    /// <returns>The contract name and version.</returns>
    /// <exception cref="InvalidOperationException">The type is not registered.</exception>
    public (string Name, int Version) GetContract(Type messageType)
    {
        Guard.AgainstNull(messageType);
        Freeze();

        return _frozenByType!.TryGetValue(messageType, out (string Name, int Version) contract)
            ? contract
            : throw new InvalidOperationException($"Message type '{messageType.Name}' is not registered in the outbox contract registry.");
    }

    [GeneratedRegex("^[a-z0-9][a-z0-9._-]*$", RegexOptions.CultureInvariant)]
    private static partial Regex ContractNamePattern();
}
