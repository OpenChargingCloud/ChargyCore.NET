/*
 * Copyright (c) 2018-2026 GraphDefined GmbH <achim.friedland@graphdefined.com>
 * This file is part of ChargyCore <https://github.com/OpenChargingCloud/ChargyCore.NET>
 *
 * Licensed under the Affero GPL license, Version 3.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *     http://www.gnu.org/licenses/agpl.html
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */

#region Usings

using System.Formats.Tar;
using System.IO.Compression;

using Org.BouncyCastle.Utilities.Bzip2;

#endregion

namespace cloud.charging.open.chargy.IO
{

    /// <summary>
    /// Unpacks the containers charge point operators wrap their transparency data in.
    ///
    /// Charge transparency records reach an EV driver as ZIP downloads, as
    /// "tar.bz2" payloads from a ChargePoint charging station, or as a single
    /// gzipped file. Chargy unpacks them all before it even tries to work out
    /// which data format is inside.
    ///
    /// Every method here fails softly: a container that cannot be read yields no
    /// entries rather than an exception, because a broken archive among several
    /// good files must not take down the whole verification. The exceptions are
    /// the "...WithinLimits" methods, which say why they could not unpack an
    /// archive, so that the archive can be kept and reported instead of silently
    /// dropped.
    ///
    /// Everything is bounded (ChargyCore.TS 0946b61): a few kilobytes of crafted
    /// archive can expand into gigabytes, so entries and bytes are counted while
    /// they are being decompressed, and an archive that exceeds a limit is
    /// refused with an <see cref="ArchiveLimitException"/>.
    /// </summary>
    public static class ArchiveReader
    {

        #region Data

        /// <summary>
        /// How deep archives may be nested inside each other: a ChargePoint
        /// download is a ZIP of "tar.bz2" payloads, and nothing legitimate goes
        /// much further than that.
        /// </summary>
        public const Int32  MaxArchiveNestingDepth  = 5;

        /// <summary>
        /// How many files one round of archive expansion may produce.
        /// </summary>
        public const Int32  MaxArchiveEntries       = 1000;

        /// <summary>
        /// How many bytes all archives of one import may decompress into, 50 MiB.
        /// </summary>
        public const Int64  MaxDecompressedBytes    = 50 * 1024 * 1024;

        #endregion


        #region Extract              (FileName, Data, MIMEType)

        /// <summary>
        /// Extract every file from an archive, or nothing when it cannot be read
        /// or exceeds the default limits.
        /// </summary>
        /// <param name="FileName">The name of the archive, used to name a single unnamed entry.</param>
        /// <param name="Data">The contents of the archive.</param>
        /// <param name="MIMEType">The type of the archive.</param>
        public static IReadOnlyList<ArchiveEntry> Extract(String                FileName,
                                                          ReadOnlyMemory<Byte>  Data,
                                                          String                MIMEType)
        {
            try
            {
                return ExtractWithinLimits(FileName, Data, MIMEType);
            }
            catch (Exception)
            {
                return [];
            }
        }

        #endregion

        #region ExtractWithinLimits  (FileName, Data, MIMEType, MaxEntries = MaxArchiveEntries, MaxBytes = MaxDecompressedBytes)

        /// <summary>
        /// Extract every file from an archive, refusing to produce more than the
        /// given number of entries or bytes.
        ///
        /// Unlike <see cref="Extract"/> this says why an archive could not be
        /// unpacked: a gzip or bzip2 stream that does not decompress throws, and
        /// so does an archive beyond a limit. A ZIP or TAR archive that simply is
        /// not one still yields no entries.
        /// </summary>
        /// <param name="FileName">The name of the archive, used to name a single unnamed entry.</param>
        /// <param name="Data">The contents of the archive.</param>
        /// <param name="MIMEType">The type of the archive.</param>
        /// <param name="MaxEntries">How many entries the archive may hold.</param>
        /// <param name="MaxBytes">How many bytes the archive may decompress into.</param>
        /// <exception cref="ArchiveLimitException">When the archive exceeds a limit.</exception>
        /// <exception cref="InvalidDataException">When a gzip or bzip2 stream cannot be decompressed.</exception>
        public static IReadOnlyList<ArchiveEntry> ExtractWithinLimits(String                FileName,
                                                                      ReadOnlyMemory<Byte>  Data,
                                                                      String                MIMEType,
                                                                      Int32                 MaxEntries  = MaxArchiveEntries,
                                                                      Int64                 MaxBytes    = MaxDecompressedBytes)
        {

            switch (MIMEType)
            {

                case ContentTypes.Zip:
                    return ExtractZip(Data, MaxEntries, MaxBytes);

                case ContentTypes.Tar:
                    return ExtractTar(Data, MaxEntries, MaxBytes);

                case ContentTypes.GZip:
                case ContentTypes.BZip2:
                    return ExtractCompressedStream(
                               FileName,
                               DecompressWithinLimit(Data, MIMEType, MaxBytes),
                               MaxEntries,
                               MaxBytes
                           );

            }

            return [];

        }

        #endregion

        #region ExtractZip           (Data)

        /// <summary>
        /// Extract every file from a ZIP archive, ignoring its directory entries,
        /// or nothing when it exceeds the default limits.
        /// </summary>
        /// <param name="Data">The contents of a ZIP archive.</param>
        public static IReadOnlyList<ArchiveEntry> ExtractZip(ReadOnlyMemory<Byte> Data)
        {
            try
            {
                return ExtractZip(Data, MaxArchiveEntries, MaxDecompressedBytes);
            }
            catch (ArchiveLimitException)
            {
                return [];
            }
        }

        #endregion

        #region ExtractZip           (Data, MaxEntries, MaxBytes)

        /// <summary>
        /// Extract every file from a ZIP archive, ignoring its directory entries,
        /// and refusing an archive beyond the given limits.
        ///
        /// The entry count and the sizes the central directory declares are
        /// checked before anything is decompressed, and the bytes actually
        /// produced are counted while decompressing — a declared size is only a
        /// claim, and a bomb is free to lie about it.
        /// </summary>
        /// <param name="Data">The contents of a ZIP archive.</param>
        /// <param name="MaxEntries">How many entries, directories included, the archive may declare.</param>
        /// <param name="MaxBytes">How many bytes the archive may decompress into.</param>
        /// <exception cref="ArchiveLimitException">When the archive exceeds a limit.</exception>
        public static IReadOnlyList<ArchiveEntry> ExtractZip(ReadOnlyMemory<Byte>  Data,
                                                             Int32                 MaxEntries,
                                                             Int64                 MaxBytes)
        {

            var entries    = new List<ArchiveEntry>();
            var totalBytes = 0L;

            try
            {

                using var stream   = AsStream(Data);
                using var zipFile  = new ZipArchive(stream, ZipArchiveMode.Read);

                if (zipFile.Entries.Count > MaxEntries)
                    throw new ArchiveLimitException($"ZIP archive entry count ({zipFile.Entries.Count}) exceeded limit ({MaxEntries}).");

                foreach (var zipEntry in zipFile.Entries)
                {

                    // A directory entry has a trailing slash and no content.
                    if (zipEntry.FullName.EndsWith('/'))
                        continue;

                    var remainingBytes = MaxBytes - totalBytes;

                    if (remainingBytes < 0 || zipEntry.Length > remainingBytes)
                        throw new ArchiveLimitException($"ZIP archive decompressed size exceeded limit ({MaxBytes} bytes).");

                    try
                    {

                        using var entryStream = zipEntry.Open();

                        var data = ReadWithinLimit(entryStream,
                                                   remainingBytes,
                                                   $"Decompressed stream exceeded limit ({remainingBytes} bytes).");

                        totalBytes += data.Length;

                        entries.Add(
                            new ArchiveEntry(
                                zipEntry.FullName,
                                data
                            )
                        );

                    }
                    catch (Exception exception) when (exception is not ArchiveLimitException)
                    {
                        // An entry using an unsupported compression method is skipped,
                        // exactly like ChargyCore.TS, which only handles "stored" and
                        // "deflate". The remaining entries are still worth having.
                    }

                }

            }
            catch (Exception exception) when (exception is not ArchiveLimitException)
            {
                return entries;
            }

            return entries;

        }

        #endregion

        #region ExtractTar           (Data)

        /// <summary>
        /// Extract every file from an uncompressed TAR archive, ignoring its
        /// directory entries, or nothing when it exceeds the default limits.
        ///
        /// Also used to probe whether a decompressed stream is a TAR archive at
        /// all, so anything that is not one has to yield no entries rather than
        /// throw.
        /// </summary>
        /// <param name="Data">The contents of a TAR archive.</param>
        public static IReadOnlyList<ArchiveEntry> ExtractTar(ReadOnlyMemory<Byte> Data)
        {
            try
            {
                return ExtractTar(Data, MaxArchiveEntries, MaxDecompressedBytes);
            }
            catch (ArchiveLimitException)
            {
                return [];
            }
        }

        #endregion

        #region ExtractTar           (Data, MaxEntries, MaxBytes)

        /// <summary>
        /// Extract every file from an uncompressed TAR archive, ignoring its
        /// directory entries, and refusing an archive beyond the given limits.
        ///
        /// Anything that is not a TAR archive still yields no entries rather
        /// than an exception.
        /// </summary>
        /// <param name="Data">The contents of a TAR archive.</param>
        /// <param name="MaxEntries">How many files the archive may hold.</param>
        /// <param name="MaxBytes">How many bytes its files may add up to.</param>
        /// <exception cref="ArchiveLimitException">When the archive exceeds a limit.</exception>
        public static IReadOnlyList<ArchiveEntry> ExtractTar(ReadOnlyMemory<Byte>  Data,
                                                             Int32                 MaxEntries,
                                                             Int64                 MaxBytes)
        {

            var entries    = new List<ArchiveEntry>();
            var totalBytes = 0L;

            try
            {

                using var stream     = AsStream(Data);
                using var tarReader  = new TarReader(stream);

                while (tarReader.GetNextEntry() is TarEntry tarEntry)
                {

                    if (tarEntry.EntryType is TarEntryType.Directory
                                           or TarEntryType.DirectoryList)
                        continue;

                    if (tarEntry.DataStream is not Stream dataStream)
                        continue;

                    if (entries.Count >= MaxEntries)
                        throw new ArchiveLimitException($"TAR archive entry count exceeded limit ({MaxEntries}).");

                    totalBytes += tarEntry.Length;

                    if (totalBytes > MaxBytes)
                        throw new ArchiveLimitException($"TAR archive size exceeded limit ({MaxBytes} bytes).");

                    using var buffer = new MemoryStream();
                    dataStream.CopyTo(buffer);

                    entries.Add(
                        new ArchiveEntry(
                            tarEntry.Name,
                            buffer.ToArray()
                        )
                    );

                }

            }
            catch (Exception exception) when (exception is not ArchiveLimitException)
            {
                // Not a TAR archive, or truncated. Whatever was read before the
                // damaged header is kept, mirroring the TypeScript reader, which
                // stops at the first unreadable header instead of failing.
                return entries;
            }

            return entries;

        }

        #endregion

        #region Decompress           (Data, MIMEType)

        /// <summary>
        /// Decompress a GZip or BZip2 stream, or yield nothing when it cannot be
        /// decompressed or exceeds the default limit.
        /// </summary>
        /// <param name="Data">The compressed data.</param>
        /// <param name="MIMEType">The type of compression.</param>
        public static ReadOnlyMemory<Byte> Decompress(ReadOnlyMemory<Byte>  Data,
                                                      String                MIMEType)
        {
            try
            {
                return DecompressWithinLimit(Data, MIMEType);
            }
            catch (Exception)
            {
                return ReadOnlyMemory<Byte>.Empty;
            }
        }

        #endregion

        #region DecompressWithinLimit(Data, MIMEType, MaxBytes = MaxDecompressedBytes)

        /// <summary>
        /// Decompress a GZip or BZip2 stream, stopping as soon as it produces more
        /// than the given number of bytes.
        /// </summary>
        /// <param name="Data">The compressed data.</param>
        /// <param name="MIMEType">The type of compression.</param>
        /// <param name="MaxBytes">How many bytes the stream may decompress into.</param>
        /// <exception cref="ArchiveLimitException">When the stream decompresses into more than the given number of bytes.</exception>
        /// <exception cref="InvalidDataException">When the stream cannot be decompressed.</exception>
        public static ReadOnlyMemory<Byte> DecompressWithinLimit(ReadOnlyMemory<Byte>  Data,
                                                                 String                MIMEType,
                                                                 Int64                 MaxBytes = MaxDecompressedBytes)
        {

            try
            {

                using var input = AsStream(Data);

                switch (MIMEType)
                {

                    case ContentTypes.GZip:
                        {
                            using var gzip = new GZipStream(input, CompressionMode.Decompress);
                            return ReadWithinLimit(gzip,  MaxBytes, $"Decompressed stream exceeded limit ({MaxBytes} bytes).");
                        }

                    case ContentTypes.BZip2:
                        {
                            // Unlike the original Apache reader this one expects the
                            // "BZh" magic number to still be there and reads it itself.
                            using var bzip2 = new CBZip2InputStream(input);
                            return ReadWithinLimit(bzip2, MaxBytes, $"Decompressed bzip2 archive exceeded limit ({MaxBytes} bytes).");
                        }

                    default:
                        return ReadOnlyMemory<Byte>.Empty;

                }

            }
            catch (Exception exception) when (exception is not InvalidDataException and not ArchiveLimitException)
            {
                // BouncyCastle reports a damaged bzip2 stream as an IOException or
                // worse; whatever it was, the stream did not decompress.
                throw new InvalidDataException($"Could not decompress the {MIMEType} stream: {exception.Message}", exception);
            }

        }

        #endregion


        #region (private) ExtractCompressedStream(FileName, Decompressed, MaxEntries, MaxBytes)

        /// <summary>
        /// Interpret a decompressed stream as a TAR archive, or — when it is not
        /// one — as a single file that had simply been compressed.
        ///
        /// "chargeIT-Testdata-02.tar.gz" holds a TAR archive; a plain ".gz" holds
        /// one file whose name is the archive's name without the last extension.
        /// Only the content can tell the two apart.
        /// </summary>
        /// <param name="FileName">The name of the archive.</param>
        /// <param name="Decompressed">The decompressed data.</param>
        /// <param name="MaxEntries">How many files a TAR archive inside may hold.</param>
        /// <param name="MaxBytes">How many bytes the files of a TAR archive inside may add up to.</param>
        private static IReadOnlyList<ArchiveEntry> ExtractCompressedStream(String                FileName,
                                                                           ReadOnlyMemory<Byte>  Decompressed,
                                                                           Int32                 MaxEntries,
                                                                           Int64                 MaxBytes)
        {

            if (Decompressed.Length == 0)
                return [];

            var tarEntries = ExtractTar(Decompressed, MaxEntries, MaxBytes);

            if (tarEntries.Count > 0)
                return tarEntries;

            var lastDot = FileName.LastIndexOf('.');

            return [
                       new ArchiveEntry(
                           lastDot > 0
                               ? FileName[..lastDot]
                               : FileName,
                           Decompressed
                       )
                   ];

        }

        #endregion

        #region (private) ReadWithinLimit(Source, MaxBytes, Message)

        /// <summary>
        /// Read a stream to its end, giving up as soon as it yields more than the
        /// given number of bytes — which is the whole point: a bomb is stopped
        /// while it is being decompressed, before it has filled the memory.
        /// </summary>
        /// <param name="Source">A (decompressing) stream.</param>
        /// <param name="MaxBytes">How many bytes it may yield.</param>
        /// <param name="Message">What to say when it yields more.</param>
        private static Byte[] ReadWithinLimit(Stream  Source,
                                              Int64   MaxBytes,
                                              String  Message)
        {

            using var output = new MemoryStream();

            var buffer = new Byte[81920];
            Int32 read;

            while ((read = Source.Read(buffer, 0, buffer.Length)) > 0)
            {

                if (output.Length + read > MaxBytes)
                    throw new ArchiveLimitException(Message);

                output.Write(buffer, 0, read);

            }

            return output.ToArray();

        }

        #endregion

        #region (private) AsStream(Data)

        /// <summary>
        /// Read a block of memory as a seekable stream, without copying it.
        /// </summary>
        /// <param name="Data">A block of memory.</param>
        private static Stream AsStream(ReadOnlyMemory<Byte> Data)

            => System.Runtime.InteropServices.MemoryMarshal.TryGetArray(Data, out var segment) &&
               segment.Array is not null

                   ? new MemoryStream(segment.Array,
                                      segment.Offset,
                                      segment.Count,
                                      writable: false)

                   : new MemoryStream(Data.ToArray(),
                                      writable: false);

        #endregion


    }

}
