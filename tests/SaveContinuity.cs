using LivingVoices;

internal static class SaveContinuity
{
    internal static void Compare(string original, string roundTrip)
    {
        var (originalIds, originalBonds) = Read(original);
        var (savedIds, savedBonds) = Read(roundTrip);
        int missingProfiles = originalIds.Except(savedIds).Count();
        int missingBonds = originalBonds.Except(savedBonds).Count();
        if (missingProfiles != 0)
            throw new InvalidDataException($"Round-trip save is missing {missingProfiles} original profile IDs.");

        Console.WriteLine($"PASS save format 11 and all {originalIds.Count} original profile IDs retained ({savedIds.Count} total).");
        Console.WriteLine($"Bond records: {originalBonds.Count} original, {savedBonds.Count} after play, {missingBonds} original keys absent.");
    }

    private static (HashSet<ulong>, HashSet<(ulong, ulong)>) Read(string path)
    {
        using var stream = File.OpenRead(path);
        using var reader = new BinaryReader(stream);
        // Meitou's MTMD v1 sidecar holds one length-prefixed entry per mod.
        if (reader.ReadUInt32() != 0x444D544D || reader.ReadInt32() != 1 || reader.ReadInt32() != 1
            || reader.ReadString() != "living_voices" || reader.ReadInt32() != stream.Length - stream.Position)
            throw new InvalidDataException($"Unexpected Living Voices sidecar container: {path}");
        int version = reader.ReadInt32();
        if (version != 11) throw new InvalidDataException($"Expected Living Voices save format 11, got {version}.");

        var ids = new HashSet<ulong>();
        for (int left = reader.ReadInt32(); left > 0; left--)
        {
            if (!ids.Add(reader.ReadUInt64())) throw new InvalidDataException("Duplicate profile ID.");
            PersonalityProfile.Read(reader, version);
        }
        var bonds = new HashSet<(ulong, ulong)>();
        for (int left = reader.ReadInt32(); left > 0; left--)
        {
            if (!bonds.Add((reader.ReadUInt64(), reader.ReadUInt64()))) throw new InvalidDataException("Duplicate bond key.");
            BondRecord.Read(reader, version);
        }
        return (ids, bonds);
    }
}
