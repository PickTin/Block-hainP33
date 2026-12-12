using System;
using System.Globalization;
using System.Text;
using System.Text.Json.Serialization;

namespace BlockChainP33
{
    public class Transaction
    {
        public string Id { get; set; }
        public string From { get; set; }
        public string To { get; set; }
        public decimal Amount { get; set; }
        public DateTime Timestamp { get; set; }

        // Public key of the sender
        public byte[] PublicKey { get; set; }

        // Digital signature of the transaction
        public string Signature { get; set; }

        public bool IsCoinbase { get; set; }

        // Transaction fee
        public decimal Fee { get; set; }

        // Legacy constructor without a fee
        public Transaction(string from, string to, decimal amount, byte[] publicKey)
            : this(from, to, amount, publicKey, 0)
        {
        }

        // Creates a regular transaction with a fee.
        // JsonConstructor allows System.Text.Json to restore transactions from P2P messages.
        [JsonConstructor]
        public Transaction(
            string from,
            string to,
            decimal amount,
            byte[] publicKey,
            decimal fee)
        {
            Id = Guid.NewGuid().ToString();
            From = from;
            To = to;
            Amount = amount;
            PublicKey = publicKey;
            Timestamp = DateTime.UtcNow;
            Signature = "";
            IsCoinbase = false;
            Fee = fee;
        }

        // Creates a mining reward transaction
        public static Transaction CreateCoinbaseTransaction(
            string minerAddress,
            decimal reward)
        {
            var tx = new Transaction(
                "COINBASE",
                minerAddress,
                reward,
                Array.Empty<byte>());

            tx.IsCoinbase = true;
            return tx;
        }

        // Returns transaction data used for digital signing
        public byte[] GetDataToSign()
        {
            var data = new StringBuilder();

            AppendField(data, Id);
            AppendField(data, From);
            AppendField(data, To);
            AppendField(data, Amount.ToString(CultureInfo.InvariantCulture));
            AppendField(data, Timestamp.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
            AppendField(data, Fee.ToString(CultureInfo.InvariantCulture));
            AppendField(data, IsCoinbase.ToString());

            return Encoding.UTF8.GetBytes(data.ToString());
        }

        // Adds a field with its length to avoid ambiguous concatenation
        private void AppendField(StringBuilder builder, string value)
        {
            value = value ?? "";

            builder.Append(value.Length);
            builder.Append(':');
            builder.Append(value);
        }

        // Returns all transaction data used for block hashing
        public string ToRawString()
        {
            string publicKey = PublicKey == null
                ? string.Empty
                : Convert.ToBase64String(PublicKey);

            return $"{Id}|{From}|{To}|{Amount.ToString(CultureInfo.InvariantCulture)}|" +
                   $"{Timestamp.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture)}|" +
                   $"{publicKey}|{Signature}|{IsCoinbase}|{Fee.ToString(CultureInfo.InvariantCulture)}";
        }

        public override string ToString()
        {
            return $"Transaction ID: {Id}, From: {From}, To: {To}, " +
                   $"Amount: {Amount}, Fee: {Fee}, Timestamp: {Timestamp}, " +
                   $"Signature: {Signature}";
        }
    }
}
