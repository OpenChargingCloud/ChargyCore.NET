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

namespace cloud.charging.open.chargy.Formats.OCMF
{

    /// <summary>
    /// What an OCMF "SA" value says about how a document was signed.
    ///
    /// OCMF names the curve and the digest in a single string, e.g.
    /// "ECDSA-secp256r1-SHA256". Two of the combinations in the wild pair a
    /// 384 bit curve with SHA-256, which is cryptographically the wrong digest
    /// for that curve — but meters were built that way and signed real charging
    /// sessions with it. Chargy has to keep verifying those exactly as they were
    /// signed, so this must never be "corrected".
    /// </summary>
    /// <param name="Name">The OCMF name of the algorithm.</param>
    /// <param name="CurveName">The name of the elliptic curve, for the ECDSA algorithms, as its defining standard spells it.</param>
    /// <param name="HashName">The digest applied before signing, or null when the message is signed directly.</param>
    /// <param name="HashDescription">How the hash is described in a verification trace.</param>
    /// <param name="SignsMessageDirectly">
    /// Whether the algorithm signs the payload itself rather than a digest of it,
    /// as EdDSA and ML-DSA do.
    /// </param>
    /// <param name="SuiteName">
    /// The name this algorithm has in the signature suite registry. OCMF spells
    /// the Edwards curves "EdDSA-Ed25519" while the registry, and everyone else,
    /// calls that one "Ed25519".
    /// </param>
    public class OCMFSignatureAlgorithm(String   Name,
                                        String?  CurveName,
                                        String?  HashName,
                                        String   HashDescription,
                                        Boolean  SignsMessageDirectly = false,
                                        String?  SuiteName            = null)
    {

        #region Properties

        /// <summary>
        /// The OCMF name of the algorithm.
        /// </summary>
        public String   Name                    { get; } = Name;

        /// <summary>
        /// The name of the elliptic curve, for the ECDSA algorithms.
        /// </summary>
        public String?  CurveName               { get; } = CurveName;

        /// <summary>
        /// The digest applied before signing.
        /// </summary>
        public String?  HashName                { get; } = HashName;

        /// <summary>
        /// How the hash is described in a verification trace.
        /// </summary>
        public String   HashDescription         { get; } = HashDescription;

        /// <summary>
        /// Whether the algorithm signs the payload itself rather than a digest of it.
        /// </summary>
        public Boolean  SignsMessageDirectly    { get; } = SignsMessageDirectly;

        /// <summary>
        /// The name this algorithm has in the signature suite registry.
        /// </summary>
        public String   SuiteName               { get; } = SuiteName ?? Name;

        #endregion

        #region Data

        /// <summary>
        /// Every signature algorithm OCMF documents have been seen to use.
        ///
        /// A null curve means Chargy recognises the algorithm but does not verify
        /// it, which is reported as an unsupported curve (UnknownSignatureFormat)
        /// rather than as a bad signature — the difference between "this cannot
        /// be checked here" and "this charging session is not what it claims".
        ///
        /// The two brainpool curves have no curve here on purpose. ChargyCore.TS
        /// does not verify them, and Chargy Web, Desktop and Mobile all run
        /// ChargyCore.TS: an EV driver has to get the same answer from this port
        /// as from those, even though BouncyCastle could check these curves. The
        /// curve each of them would be is kept in the comment beside it, should
        /// ChargyCore.TS ever add them.
        ///
        /// The two secp192 curves are outdated, but in use by stations in the
        /// field. Both implementations verify them (upstream abfdc36), and the
        /// record processor adds a warning to such a session.
        /// </summary>
        private static readonly OCMFSignatureAlgorithm[] known = [

            // The OCMF standard algorithms.
            new ("ECDSA-secp256r1-SHA256",       "secp256r1",        "SHA256",  "SHA256"),
            new ("ECDSA-secp192k1-SHA256",       "secp192k1",        "SHA256",  "SHA256"),
            new ("ECDSA-secp192r1-SHA256",       "secp192r1",        "SHA256",  "SHA256, 256 Bits, hex"),
            new ("ECDSA-secp256k1-SHA256",       "secp256k1",        "SHA256",  "SHA256, 256 Bits, hex"),
            new ("ECDSA-brainpool256r1-SHA256",  null,               "SHA256",  "SHA256, 256 Bits, hex"),   // brainpoolP256r1

            // Cryptographically the wrong digest for the curve — but meters were
            // built this way, so their signatures have to keep verifying.
            new ("ECDSA-secp384r1-SHA256",       "secp384r1",        "SHA256",  "SHA256, 256 Bits, hex"),
            new ("ECDSA-brainpool384r1-SHA256",  null,               "SHA256",  "SHA256, 256 Bits, hex"),   // brainpoolP384r1

            // Not part of the OCMF standard, but in use.
            new ("ECDSA-secp384r1-SHA384",       "secp384r1",        "SHA384",  "SHA384, 384 Bits, hex"),
            new ("ECDSA-brainpool384r1-SHA384",  null,               "SHA384",  "SHA384, 384 Bits, hex"),   // brainpoolP384r1
            new ("ECDSA-secp521r1-SHA512",       "secp521r1",        "SHA512",  "SHA512, 512 Bits, hex"),

            // These sign the payload itself, with no separate digest step.
            new ("EdDSA-Ed25519",                null,               null,      "none; message signed directly", SignsMessageDirectly: true, SuiteName: "Ed25519"),
            new ("EdDSA-Ed448",                  null,               null,      "none; message signed directly", SignsMessageDirectly: true, SuiteName: "Ed448"),
            new ("ML-DSA-44",                    null,               null,      "none; message signed directly", SignsMessageDirectly: true),
            new ("ML-DSA-65",                    null,               null,      "none; message signed directly", SignsMessageDirectly: true),
            new ("ML-DSA-87",                    null,               null,      "none; message signed directly", SignsMessageDirectly: true),
            .. OCMFKeyProfiles.Names.Select(name => new OCMFSignatureAlgorithm(name, null, null, "Composite", true))

        ];

        /// <summary>
        /// What an OCMF document is signed with when it does not say.
        /// </summary>
        public static OCMFSignatureAlgorithm Default
            => known[0];

        /// <summary>
        /// Every signature algorithm OCMF documents have been seen to use.
        /// </summary>
        public static IReadOnlyList<OCMFSignatureAlgorithm> All
            => known;

        #endregion


        #region (static) TryGet(SA)

        /// <summary>
        /// The signature algorithm the given OCMF "SA" value names.
        /// </summary>
        /// <param name="SA">An OCMF signature algorithm name, or null.</param>
        public static OCMFSignatureAlgorithm? TryGet(String? SA)
        {

            if (SA is null || SA.Length == 0)
                return Default;

            foreach (var algorithm in known)
                if (algorithm.Name == SA)
                    return algorithm;

            return null;

        }

        #endregion

        #region (override) ToString()

        /// <summary>
        /// Return a text representation of this signature algorithm.
        /// </summary>
        public override String ToString()

            => Name;

        #endregion


    }

}
