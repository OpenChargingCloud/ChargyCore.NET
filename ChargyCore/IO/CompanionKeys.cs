/*
 * Copyright (c) 2018-2027 GraphDefined GmbH <achim.friedland@graphdefined.com>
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

namespace cloud.charging.open.chargy.IO
{

    /// <summary>
    /// The public keys that arrived in one container — an archive, a PDF, or the
    /// files handed over as they are — next to the documents they belong to.
    ///
    /// A key never reaches the documents of another container: two archives can use
    /// the same file names for different meters. Which container a file came from is
    /// what this library observed while unpacking, never what a document states.
    /// </summary>
    internal sealed class CompanionKeys
    {

        private readonly Dictionary<String, HashSet<String>> keys = new (StringComparer.Ordinal);

        /// <summary>
        /// The keys found by their own statements rather than by a file name, e.g.
        /// those of ChargePoint.
        /// </summary>
        public List<PublicKey> PublicKeys { get; } = [];

        /// <summary>
        /// Add the key of a public key file.
        /// </summary>
        /// <param name="Id">The identification within its file name.</param>
        /// <param name="PublicKeyHEX">The key, hexadecimal.</param>
        public void Add(String Id, String PublicKeyHEX)
        {

            if (!keys.TryGetValue(Id, out var candidates))
                keys.Add(Id, candidates = new HashSet<String>(StringComparer.Ordinal));

            candidates.Add(PublicKeyHEX.ToLowerInvariant());

        }

        /// <summary>
        /// How many files there are that could need one of the keys.
        /// </summary>
        public Int32            Documents     { get; set; }

        /// <summary>
        /// How many OCMF documents there are. One file can contain several.
        /// </summary>
        public Int32            OCMFDocuments { get; set; }

        /// <summary>
        /// The keys to try on an OCMF document. The signature decides which of them
        /// belongs to it. The name of the file only says which one to try first.
        ///
        /// With more attempts than <see cref="ContentFormatDetector.MaxKeyAttempts"/>
        /// only the key with the name of the document is left.
        /// </summary>
        /// <param name="Id">The identification within the file name of the document.</param>
        public IReadOnlyList<String> ForOCMF(String Id)
        {

            var named  = ByName(Id);
            var all    = named.Concat(Sorted(keys.Values.SelectMany(candidates => candidates))).
                               Distinct().
                               ToArray();

            return (Int64) all.Length * OCMFDocuments <= ContentFormatDetector.MaxKeyAttempts
                       ? all
                       : named.Length == 1
                             ? named
                             : [];

        }

        /// <summary>
        /// The key files for a document that contains its key: those with its name, or
        /// one without a name of its own beside the only document.
        /// </summary>
        /// <param name="Id">The identification within the file name of the document.</param>
        public IReadOnlyList<String> For(String Id)

            => keys.ContainsKey(Id) || Documents != 1 || keys.Count != 1
                   ? ByName(Id)
                   : ByName("");

        private String[] ByName(String Id)

            => keys.TryGetValue(Id, out var candidates)
                   ? Sorted(candidates)
                   : [];

        private static String[] Sorted(IEnumerable<String> Keys)

            => [.. Keys.Order(StringComparer.Ordinal)];

        /// <summary>
        /// The keys by their names, without the names that stand for different keys.
        /// </summary>
        public IReadOnlyDictionary<String, String> Unambiguous

            => keys.Where       (candidates => candidates.Value.Count == 1).
                    ToDictionary(candidates => candidates.Key,
                                 candidates => candidates.Value.First(),
                                 StringComparer.Ordinal);

    }

}
