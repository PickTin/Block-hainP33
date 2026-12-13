using System;
using System.Collections.Generic;
using System.Linq;

namespace BlockChainP33
{
    public record MerkleProofStep(string Hash, bool IsLeft);

    public class MerkleService
    {
        private readonly HashingService _hashingService = new HashingService();

        public string ComputeMerkleRoot(List<Transaction> transactions)
        {
            var level = GetLeafHashes(transactions);
            if (level.Count == 0)
                return string.Empty;

            while (level.Count > 1)
                level = GetParentLevel(level);

            return level[0];
        }

        public List<MerkleProofStep> CreateProof(List<Transaction> transactions, int index)
        {
            if (index < 0 || index >= transactions.Count)
                throw new ArgumentOutOfRangeException(nameof(index));

            var proof = new List<MerkleProofStep>();
            var level = GetLeafHashes(transactions);

            while (level.Count > 1)
            {
                int sibling = index ^ 1;
                proof.Add(new MerkleProofStep(level[Math.Min(sibling, level.Count - 1)], sibling < index));
                index /= 2;
                level = GetParentLevel(level);
            }

            return proof;
        }

        public bool VerifyProof(
            Transaction transaction,
            IReadOnlyList<MerkleProofStep>? proof,
            string expectedRoot,
            int transactionCount)
        {
            if (proof == null || proof.Count > 31 || transactionCount < 1 || !IsHash(expectedRoot))
                return false;

            long index = 0;
            for (int level = 0; level < proof.Count; level++)
            {
                var step = proof[level];
                if (step == null || !IsHash(step.Hash))
                    return false;

                if (step.IsLeft)
                    index |= 1L << level;
            }

            if (index >= transactionCount)
                return false;

            string hash = _hashingService.ComputeHash(transaction.ToRawString());
            int count = transactionCount;
            foreach (var step in proof)
            {
                if (count <= 1 || (index + 1 == count && !step.IsLeft && step.Hash != hash))
                    return false;

                hash = step.IsLeft
                    ? _hashingService.ComputeHash(step.Hash + hash)
                    : _hashingService.ComputeHash(hash + step.Hash);

                index /= 2;
                count = count / 2 + count % 2;
            }

            return count == 1 && string.Equals(hash, expectedRoot, StringComparison.Ordinal);
        }

        private List<string> GetLeafHashes(List<Transaction> transactions)
        {
            return transactions.Select(tx => _hashingService.ComputeHash(tx.ToRawString())).ToList();
        }

        private List<string> GetParentLevel(List<string> level)
        {
            var parents = new List<string>();
            for (int i = 0; i < level.Count; i += 2)
            {
                var right = i + 1 < level.Count ? level[i + 1] : level[i];
                parents.Add(_hashingService.ComputeHash(level[i] + right));
            }

            return parents;
        }

        private static bool IsHash(string hash)
        {
            return hash is { Length: 64 } && hash.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
        }
    }
}
