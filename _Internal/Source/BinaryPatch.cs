using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Numerics;
using System.Security.Cryptography;

namespace WorkChatMini
{
    // The difference between two builds of the app. Most of the EXE is the .NET runtime, which rarely changes,
    // so a patch is a list of pieces to copy from the installed EXE and the bytes that are new.
    // This file is also compiled by _Internal/Tools/New-UpdatePatches.ps1, which writes the patches.
    public static class BinaryPatch
    {
        private const uint Magic = 0x31505754; // "TWP1"
        private const int Block = 32, Step = 16, MinimumCopy = 24;
        private const ulong Prime = 0x9E3779B97F4A7C15UL;

        // Layout: magic, new length, SHA-256 of the old file, then Brotli: (literal length, literal, copy offset, copy length)*.
        public static void Create(string oldPath, string newPath, string patchPath)
        {
            byte[] older = File.ReadAllBytes(oldPath), newer = File.ReadAllBytes(newPath);
            // Every 16th position of the old file, by the hash of the 32 bytes there. The first one wins.
            int bits = 24;
            var table = new int[1 << bits];
            for (int at = 0; at + Block <= older.Length; at += Step)
            {
                int slot = Slot(older, at, bits);
                if (table[slot] == 0) table[slot] = at + 1;
            }
            using var output = new FileStream(patchPath, FileMode.Create, FileAccess.Write);
            Span<byte> head = stackalloc byte[12];
            BinaryPrimitives.WriteUInt32LittleEndian(head, Magic);
            BinaryPrimitives.WriteInt64LittleEndian(head[4..], newer.Length);
            output.Write(head);
            output.Write(SHA256.HashData(older));
            using var brotli = new BrotliStream(output, CompressionLevel.SmallestSize);
            using var writer = new BinaryWriter(brotli);
            int literal = 0, next = 0, expected = 0;
            while (next + Block <= newer.Length)
            {
                // The likeliest place is right after the previous piece.
                int from = -1, length = 0;
                Try(expected + (next - literal));
                if (length < 256) Try(table[Slot(newer, next, bits)] - 1);
                if (length < MinimumCopy) { next++; continue; }
                int back = 0;
                while (next - back > literal && from - back > 0 && newer[next - back - 1] == older[from - back - 1]) back++;
                Emit(next - back, from - back, length + back);
                continue;

                void Try(int candidate)
                {
                    if (candidate < 0 || candidate >= older.Length) return;
                    int same = older.AsSpan(candidate).CommonPrefixLength(newer.AsSpan(next));
                    if (same > length) (from, length) = (candidate, same);
                }
            }
            Emit(newer.Length, 0, 0);

            void Emit(int start, int from, int length)
            {
                writer.Write7BitEncodedInt(start - literal);
                writer.Write(newer, literal, start - literal);
                writer.Write7BitEncodedInt(from);
                writer.Write7BitEncodedInt(length);
                literal = next = start + length;
                expected = from + length;
            }
        }

        // Rebuilds the new file and stops at anything that does not fit; the caller still compares its SHA-256.
        public static void Apply(string oldPath, string patchPath, string newPath, long maximumLength, System.Threading.CancellationToken token)
        {
            using var older = new FileStream(oldPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            using var input = new FileStream(patchPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            byte[] head = new byte[12 + 32];
            input.ReadExactly(head);
            long total = BinaryPrimitives.ReadInt64LittleEndian(head.AsSpan(4));
            if (BinaryPrimitives.ReadUInt32LittleEndian(head) != Magic || total <= 0 || total > maximumLength)
                throw new InvalidDataException("Not a usable update patch.");
            if (!SHA256.HashData(older).AsSpan().SequenceEqual(head.AsSpan(12)))
                throw new InvalidDataException("The patch belongs to another build.");
            using var brotli = new BrotliStream(input, CompressionMode.Decompress);
            using var reader = new BinaryReader(brotli);
            using var output = new FileStream(newPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            byte[] buffer = new byte[81920];
            long written = 0;
            while (written < total)
            {
                int literal = reader.Read7BitEncodedInt();
                if (literal < 0 || literal > total - written) throw new InvalidDataException("Damaged update patch.");
                Copy(brotli, literal);
                int from = reader.Read7BitEncodedInt(), length = reader.Read7BitEncodedInt();
                if (from < 0 || length < 0 || length > total - written || (long)from + length > older.Length || literal + length == 0)
                    throw new InvalidDataException("Damaged update patch.");
                older.Position = from;
                Copy(older, length);
            }

            void Copy(Stream source, int count)
            {
                written += count;
                while (count > 0)
                {
                    token.ThrowIfCancellationRequested();
                    int read = source.Read(buffer, 0, Math.Min(buffer.Length, count));
                    if (read == 0) throw new InvalidDataException("Damaged update patch.");
                    output.Write(buffer, 0, read);
                    count -= read;
                }
            }
        }

        private static int Slot(byte[] data, int at, int bits)
        {
            ReadOnlySpan<byte> block = data.AsSpan(at, Block);
            ulong hash = 0;
            for (int i = 0; i < Block; i += 8)
                hash = BitOperations.RotateLeft((hash ^ BinaryPrimitives.ReadUInt64LittleEndian(block[i..])) * Prime, 29);
            return (int)((hash * Prime) >> (64 - bits));
        }
    }
}
