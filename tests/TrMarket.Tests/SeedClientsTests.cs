using System.Buffers.Binary;
using TrMarket.Common.Domain;
using TrMarket.Data.Seed;

namespace TrMarket.Tests;

/// <summary>
/// Guards the constant seed hashes, which are written by hand instead of by PasswordHasher.
/// </summary>
public class SeedClientsTests
{
    [Fact]
    public void Seed_HasOneAdminAndUniqueUsernames()
    {
        var clients = SeedClients.All();

        Assert.Single(clients, c => c.Role == ClientRole.Admin);
        Assert.Equal(clients.Length, clients.Select(c => c.Username).Distinct().Count());
    }

    [Fact]
    public void Seed_PasswordHashes_AreIdentityV3Sha512With100kIterations()
    {
        foreach (var client in SeedClients.All())
        {
            var bytes = Convert.FromBase64String(client.PasswordHash);

            // Identity V3 layout: 0x01, PRF, iteration count, salt length (big-endian uint32), salt, 256-bit subkey.
            Assert.Equal(0x01, bytes[0]);
            Assert.Equal(2u, BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(1)));   // HMACSHA512
            Assert.Equal(100_000u, BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(5)));
            var saltLength = (int)BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(9));
            Assert.Equal(16, saltLength);
            Assert.Equal(13 + saltLength + 32, bytes.Length);
        }
    }
}
