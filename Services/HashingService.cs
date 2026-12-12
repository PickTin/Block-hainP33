
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace BlockChainP33
{
    // Сервіс хешування
    public class HashingService
    {
        public string ComputeBlockHash(Block block)
        {
            var blockData = new StringBuilder();

            // Основні дані блоку
            AppendField(blockData, block.Index.ToString(CultureInfo.InvariantCulture));
            AppendField(blockData, block.Data);
            AppendField(blockData, block.PrevHash);
            AppendField(blockData, block.TimeStamp.ToString("O", CultureInfo.InvariantCulture));

            // Транзакції блоку
            var transactions = block.Transactions ?? new List<Transaction>();

            AppendField(blockData, transactions.Count.ToString(CultureInfo.InvariantCulture));

            foreach (var transaction in transactions)
            {
                AppendField(blockData, transaction.ToRawString());
            }

            // Merkle Root та дані майнера
            AppendField(blockData, block.MerkleRoot);
            AppendField(blockData, block.Author);

            // Параметри майнінгу
            AppendField(blockData, block.Nonce.ToString(CultureInfo.InvariantCulture));
            AppendField(blockData, block.Difficulty.ToString(CultureInfo.InvariantCulture));

            return ComputeHash(blockData.ToString());
        }

        // Додає поле з його довжиною, щоб уникнути неоднозначного з'єднання даних
        private void AppendField(StringBuilder builder, string value)
        {
            value = value ?? "";

            builder.Append(value.Length);
            builder.Append(':');
            builder.Append(value);
        }

        // Обчислення SHA256-хешу
        public string ComputeHash(string data)
        {
            using (var sha256 = SHA256.Create())
            {
                var bytes = Encoding.UTF8.GetBytes(data);
                var hashBytes = sha256.ComputeHash(bytes);

                StringBuilder builder = new StringBuilder();

                foreach (var b in hashBytes)
                {
                    builder.Append(b.ToString("x2"));
                }

                return builder.ToString();
            }
        }
    }
}
