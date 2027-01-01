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
                keys.Add(Id, candidates = new HashSet<String>(StringComparer.OrdinalIgnoreCase));

            candidates.Add(PublicKeyHEX);

        }

        /// <summary>
        /// The keys that could belong to a document: those with its name or, when all
        /// keys of the container have one name, those. More than one contradict each other.
        /// </summary>
        /// <param name="Id">The identification within the file name of the document.</param>
        public IReadOnlyCollection<String> CandidatesFor(String Id)

            => keys.TryGetValue(Id, out var byName)
                   ? byName
                   : keys.Count == 1
                         ? keys.Values.First()
                         : [];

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
