using System.Collections.Generic;

namespace BlockChainP33.Models
{
    public sealed class TransactionProofData
    {
        public Transaction? Transaction { get; init; }
        public int? BlockIndex { get; init; }
        public string? BlockHash { get; init; }
        public List<MerkleProofStep>? Proof { get; init; }
    }

    public sealed record TransactionLookupResult(
        TransactionProofData? Data,
        string Message,
        string? Source = null,
        bool Verified = false,
        int? Confirmations = null,
        string? MerkleRoot = null);
}
