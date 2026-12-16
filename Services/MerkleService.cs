
using System;
using System.Collections.Generic;
using System.Linq;

namespace BlockChainP33
{
    public class MerkleService
    {
        private readonly HashingService _hashingService = new HashingService();

        public string ComputeMerkleRoot(List<Transaction> transactions)
        {
            if (transactions == null || transactions.Count == 0)
                return string.Empty;

            var levels = GetTreeLevels(transactions);
            return levels[levels.Count - 1][0];
        }

        public List<List<string>> GetTreeLevels(List<Transaction> transactions)
        {
            var levels = new List<List<string>>();

            if (transactions == null || transactions.Count == 0)
                return levels;

            var currentLevel = transactions
                .Select(tx => _hashingService.ComputeHash(tx.ToRawString()))
                .ToList();

            levels.Add(new List<string>(currentLevel));

            while (currentLevel.Count > 1)
            {
                var nextLevel = new List<string>();

                for (int i = 0; i < currentLevel.Count; i += 2)
                {
                    string left = currentLevel[i];
                    string right = i + 1 < currentLevel.Count
                        ? currentLevel[i + 1]
                        : left;

                    nextLevel.Add(
                        _hashingService.ComputeHash(left + right)
                    );
                }

                currentLevel = nextLevel;
                levels.Add(new List<string>(currentLevel));
            }

            return levels;
        }

        public List<MerkleProofStep> GenerateProof(
            List<Transaction> transactions,
            int transactionIndex)
        {
            if (transactions == null ||
                transactionIndex < 0 ||
                transactionIndex >= transactions.Count)
            {
                throw new ArgumentException("Invalid transaction index.");
            }

            var proof = new List<MerkleProofStep>();

            var currentLevel = transactions
                .Select(tx => _hashingService.ComputeHash(tx.ToRawString()))
                .ToList();

            int currentIndex = transactionIndex;

            while (currentLevel.Count > 1)
            {
                int siblingIndex = currentIndex % 2 == 0
                    ? currentIndex + 1
                    : currentIndex - 1;

                if (siblingIndex >= currentLevel.Count)
                    siblingIndex = currentIndex;

                proof.Add(new MerkleProofStep
                {
                    Hash = currentLevel[siblingIndex],
                    IsLeft = siblingIndex < currentIndex
                });

                var nextLevel = new List<string>();

                for (int i = 0; i < currentLevel.Count; i += 2)
                {
                    string left = currentLevel[i];
                    string right = i + 1 < currentLevel.Count
                        ? currentLevel[i + 1]
                        : left;

                    nextLevel.Add(
                        _hashingService.ComputeHash(left + right)
                    );
                }

                currentLevel = nextLevel;
                currentIndex /= 2;
            }

            return proof;
        }

        public bool VerifyProof(
            Transaction transaction,
            List<MerkleProofStep> proof,
            string expectedRoot)
        {
            if (transaction == null ||
                proof == null ||
                string.IsNullOrWhiteSpace(expectedRoot))
            {
                return false;
            }

            string currentHash =
                _hashingService.ComputeHash(transaction.ToRawString());

            foreach (var step in proof)
            {
                currentHash = step.IsLeft
                    ? _hashingService.ComputeHash(step.Hash + currentHash)
                    : _hashingService.ComputeHash(currentHash + step.Hash);
            }

            return currentHash == expectedRoot;
        }
    }

    public class MerkleProofStep
{
    public string Hash { get; set; } = string.Empty;
    public bool IsLeft { get; set; }
}
}
