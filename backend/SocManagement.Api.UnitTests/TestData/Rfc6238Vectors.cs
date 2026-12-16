namespace SocManagement.Api.UnitTests.TestData;

public static class Rfc6238Vectors
{
    public const string Secret = "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ";

    public static TheoryData<long, string> Sha1 => new()
    {
        { 59L, "94287082" },
        { 1111111109L, "07081804" },
        { 1111111111L, "14050471" },
        { 1234567890L, "89005924" },
        { 2000000000L, "69279037" },
        { 20000000000L, "65353130" }
    };
}
