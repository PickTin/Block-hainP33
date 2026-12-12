
using System.Collections.Generic;
using System.Linq;

namespace BlockChainP33
{
    // Сервіс побудови дерева Меркла
    public class MerkleService
    {
        private readonly HashingService _hashingService;

        public MerkleService()
        {
            _hashingService = new HashingService();
        }

        // Обчислення кореня дерева Меркла
        public string ComputeMerkleRoot(List<Transaction> transactions)
        {
            var transactionHashes = transactions
                .Select(t => _hashingService.ComputeHash(t.ToRawString()))
                .ToList();

            if (transactionHashes.Count == 0)
                return string.Empty;

            while (transactionHashes.Count > 1)
            {
                var newLevel = new List<string>();

                for (int i = 0; i < transactionHashes.Count; i += 2)
                {
                    string leftHash = transactionHashes[i];

                    // Якщо кількість хешів непарна, дублюємо останній
                    string rightHash = i + 1 < transactionHashes.Count
                        ? transactionHashes[i + 1]
                        : leftHash;

                    string combinedHash = _hashingService.ComputeHash(
                        leftHash + rightHash);

                    newLevel.Add(combinedHash);
                }

                transactionHashes = newLevel;
            }

            return transactionHashes[0];
        }
    }
}
