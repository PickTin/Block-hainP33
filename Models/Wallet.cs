
using System;
using System.Security.Cryptography;

namespace BlockChainP33
{
    public class Wallet
    {
        private readonly byte[] _publicKey;
        private readonly byte[] _privateKey;

        public string Name { get; set; }

        public string Address { get; set; }

        public byte[] PublicKey => (byte[])_publicKey.Clone();

        public Wallet(string name, string address, byte[] publicKey, byte[] privateKey)
        {
            if (string.IsNullOrWhiteSpace(name))
                throw new ArgumentException("Wallet name is required.");

            if (string.IsNullOrWhiteSpace(address))
                throw new ArgumentException("Wallet address is required.");

            if (publicKey == null || publicKey.Length == 0)
                throw new ArgumentException("Public key is required.");

            if (privateKey == null || privateKey.Length == 0)
                throw new ArgumentException("Private key is required.");

            Name = name;
            Address = address;
            _publicKey = (byte[])publicKey.Clone();
            _privateKey = (byte[])privateKey.Clone();
        }

        // Signs data using the private key
        public byte[] Sign(byte[] data)
        {
            if (data == null)
                throw new ArgumentNullException(nameof(data));

            using var ecdsa = ECDsa.Create();

            ecdsa.ImportECPrivateKey(_privateKey, out _);

            return ecdsa.SignData(data, HashAlgorithmName.SHA256);
        }

        // Exports a copy of the private key for local storage
        internal byte[] ExportPrivateKey()
        {
            return (byte[])_privateKey.Clone();
        }
    }
}
