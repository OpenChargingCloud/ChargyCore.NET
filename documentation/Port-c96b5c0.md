# Audit trail / Prüfpfad

Target / Ziel ChargyCore.TS c96b5c0183331631c6c037cb02c0ca7089a31309, base / Basis ChargyCore.NET 8a31149ddde3bd678b91bbe73a151720a16666fa.
Sibling projects / Nachbarprojekte Styx a6be9f3601bcad1fb905b564a7de556d9966fb5e, Hermod 7ac83fa80abb1a5da5508491b184fb6ea943375e. .NET 11. No new packages / Keine neuen Pakete.

## 1. Document keys and imports / Dokumentenschlüssel und Import

Use ContentFormatDetector.DetectAndConvertContentFormat and iterate ChargeTransparencyRecord.Originals in input order. GetBytes returns a copy of the expanded file. Keys, Pipeline, Signatures, MeterIndex and Sessions belong to this input. Compare positions even for identical session IDs. Detached key files are provided to each original. Conflicting claims across originals are reported separately. MatchesDocumentKey folds only hexadecimal digests. AmbiguousPublicKey rejects multiple algorithm and raw SHA-256 identities before verification. A merged dual CTR has no document signature.

ChargeTransparencyRecord.Originals enthält nach DetectAndConvertContentFormat pro entpackter Datei die Originalbytes über GetBytes, Belegstellen in Keys, Pipeline, Signatures, MeterIndex und Sessions. Auch bei gleicher Sitzungs-ID zählt die Position. Lose Schlüsseldateien stehen jedem Original zur Verfügung. Widersprüche zwischen Originalen bleiben als Befund erhalten. MatchesDocumentKey ignoriert die Schreibweise nur bei Hex-Digests. Mehrere Identitäten aus Algorithmus und SHA-256 der Rohbytes ergeben vor der Prüfung AmbiguousPublicKey. Die zusammengeführte CTR-EV-Ansicht trägt keine Dokumentensignatur.

NUnit DocumentSignaturesTests, ImportIsolationTests, PTBAuditRegressionTests. Reference / Referenz ctr-collision, ctr-reverse, ctr-external-conflict, ctr-external-conflict-reversed.

## 2. Energy and session outcomes / Energie und Sitzungsbefunde

Inspect ChargingSession.Dimensions for the verifier result before legacy grading, per-reading outcomes, signature scope, completeness, time order, key usage and trust, EV and register decisions. EnergyQuantities.StationDeltaEnergy checks every descriptor before subtracting. A null result carries an Issue. AssessImportLimit evaluates an exclusion in exact joules.

ChargingSession.Dimensions trennt Prüferstatus vor der bisherigen Gesamtwertung, Messwertbefunde, Signaturumfang, Vollständigkeit, Zeitfolge, Schlüsselnutzung und Vertrauen, Fahrzeugabgleich und Registerentscheidungen. EnergyQuantities.StationDeltaEnergy prüft alle Einheiten vor der Subtraktion. Bei null benennt Issue den Grund. AssessImportLimit prüft die Ausschlussregel in exakten Joule.

NUnit EnergyNormalizationTests. Reference / Referenz energy-conflict, chargeIT-Testdata-02 (116765 − 110281) × 0.1 Wh = 2334240 J.

## 3. OCMF profiles / OCMF-Profile

OCMFKeyProfiles.Resolve binds algorithm, length and canonical SPKI. OCMFDocument.Composite exposes context, prehash, representative and both results. Only two valid components pass. OCMFProfileTests uses the five original TS files tests/fixtures/POISession/composite at the target commit and a freshly signed P-521 payload. This tests the cryptography of hybrid-* separately from WWCP publication and witness authorization.

OCMFKeyProfiles.Resolve bindet Verfahren, Länge und kanonisches SPKI. OCMFDocument.Composite enthält Kontext, Vorhash, gebundene Nachricht und beide Ergebnisse. Nur zwei gültige Komponenten genügen. OCMFProfileTests verwendet die fünf unveränderten TS-Dateien aus tests/fixtures/POISession/composite des Zielcommits und eine frisch signierte P-521-Nachricht. Die Kryptographie von hybrid-* wird getrennt von WWCP-Veröffentlichung und Zeugenautorisierung geprüft.

### PublishedMeterEvidence.Evaluate

Supply the original PTB bytes, a PublicationPolicy from a separate source and an explicit DateTimeOffset. This offline profile supports one historical version, a station inclusion path, one EVSE with one meter key, one checkpoint, Ed25519 operator and witness signatures and a TA-2 anchor. It requires independently pinned effective tree and checkpoint digests. It returns computed leaf and root hashes and separate reading results. Other proof shapes, key rollovers and revocation lists need separate validation. No WWCP runtime dependency. Reference source WWCP_POI.TS 3411606643ae516a6d1db64dfdb72b3b7c712c9d.

Originale PTB-Bytes, extern beschaffte PublicationPolicy und festen Auswertungszeitpunkt übergeben. Unterstützt werden eine historische Version, ein Stationspfad, eine EVSE mit einem Zählerschlüssel, ein Checkpoint, Ed25519-Betreiber und -Zeugen sowie TA-2. Baum- und Checkpoint-Hash sind zusätzlich extern vorzugeben. Die Ausgabe trennt Blatt- und Wurzelhashes von Messwertbefunden. Andere Nachweisformen, Schlüsselwechsel und Sperrlisten erfordern eigene Prüfungen.

NUnit PublishedMeterEvidenceTests. Reference / Referenz hybrid-*, trust-published, trust-wrong-anchor, trust-current, trust-historical.

## 4. Reports, decisions and VEP / Bericht, Entscheidungen und VEP

Audit.VerificationReport.Create copies inputs and runs an offline detector. Read and FromMcbor validate the embedded TS schemas and original canonical bytes. EquivalentTo compares every field except software. Sha256 includes the producer. Only fresh reports can be signed. VerificationDecisionLog.Verify reconstructs all decisions with positional JSON pointers. VerificationEvidencePackage.Replay requires two caller-selected ES384 COSE public keys and an approved SHA-256 policy digest. Accepted means the report reproduced, including negative readings. The embedded schema fixes the name to @open-charging-cloud/chargy-core. Version 0.22.2-dotnet distinguishes the producer. Unmodified TS replay reports /software/version as a difference.

Audit.VerificationReport.Create kopiert die Originale vor dem Offline-Lauf. Read und FromMcbor prüfen die eingebetteten TS-Schemata und die kanonischen Bytes. EquivalentTo vergleicht alle Felder bis auf software. Sha256 enthält den Produzenten. Nur frisch erzeugte Berichte sind signierbar. VerificationDecisionLog.Verify rekonstruiert alle Entscheidungen mit positionsbezogenen JSON-Pointern. VerificationEvidencePackage.Replay benötigt zwei extern ausgewählte ES384-COSE-Schlüssel und den freigegebenen SHA-256-Policy-Hash. Accepted bestätigt die Reproduktion auch bei abgelehnten Messwerten. Der Name ist im Schema fest vorgegeben. Die Version 0.22.2-dotnet kennzeichnet den Produzenten. Unverändertes TS meldet /software/version als Abweichung.

NUnit AuditReportTests. Reference / Referenz vep-valid, vep-negative, vep-input, vep-missing, vep-policy, vep-exchanged, vep-log.

## 5. Measurement uncertainty / Messunsicherheit

EV.MeasurementUncertainty.CalculateEnergyBalance accepts signed BalanceTerm inputs and a BalancePolicy. Variance is an exact fraction in J². The guard band compares squared margins before rounding. Quantization adds q²/12 once unless included. Missing uncertainties retain a reason. Pass balance to VerificationReport.Create or VerificationEvidencePackage.Create for v4. The reader recalculates signs, source linkage and budgets. Replay additionally checks the original interval, station and vehicle. DCC verification remains notEvaluated.

EV.MeasurementUncertainty.CalculateEnergyBalance verarbeitet vorzeichenbehaftete BalanceTerm-Beiträge und die BalancePolicy. Die Varianz ist ein exakter Bruch in J². Die Entscheidung vergleicht quadrierte Abstände vor der Rundung. Quantisierung trägt q²/12 einmal bei, sofern noch nicht enthalten. Fehlende Unsicherheiten behalten ihren Grund. Mit balance erzeugen VerificationReport.Create und VerificationEvidencePackage.Create v4. Der Leser prüft Vorzeichen, Quellen und Budgets. Die Reproduktion prüft zusätzlich Originalintervall, Station und Fahrzeug. DCC bleibt notEvaluated.

NUnit MeasurementUncertaintyTests, AuditReportTests. New cases beyond the 80 vectors / Neue Fälle außerhalb der 80 Vektoren. Two 10 Wh terms with opposite signs at ρ = 0.5 give 100 Wh² = 1296000000 J². At k = 2 and a 100 Wh residual, tolerances 120, 120 − 10⁻³⁷, 80 and 80 − 10⁻³⁷ Wh give conforming, indeterminate, indeterminate and nonConforming.

### Key provenance in reports / Schlüsselherkunft im Bericht

VerificationReport.Create(inputs, rules, createdAt, balance, trust) snapshots MeterTrustPolicy before importing. Omit both optional policies for v1. Direct Bindings give v2. An external PublicationPolicy in Verifier selects v3. A BalancePolicy selects v4 with either mode or none. Sources are checked per original OCMF document, SPKI and timestamp. Multiple votes by a single operator at one instant are ambiguous. A snapshot only yields current-only. Read validates internal consistency. Reproduce runs verification again. For packages, provide the same independent meterTrust to Create and Replay. This provider archives a digest of the local WWCP pins and requires those pins again on replay. General TS verifier plug-ins and archived TS WWCP policy objects are outside this profile.

VerificationReport.Create(inputs, rules, createdAt, balance, trust) kopiert die MeterTrustPolicy vor dem Import. Ohne beide Optionen entsteht v1, mit Bindings v2, mit externer PublicationPolicy in Verifier v3. Eine BalancePolicy wählt v4 in allen drei Varianten. Die Prüfung umfasst je OCMF-Original den SPKI und jeden Messzeitpunkt. Doppelte Stimmen desselben Betreibers zum selben Zeitpunkt sind mehrdeutig. Ein aktueller Stand ergibt höchstens current-only. Read prüft die innere Konsistenz. Reproduce prüft die Originale erneut. Bei Paketen dieselbe unabhängige meterTrust an Create und Replay übergeben. Das WWCP-Profil archiviert einen Hash der externen Vorgaben und benötigt sie beim Replay erneut. Beliebige TS-Prüfer und archivierte TS-WWCP-Policy-Objekte werden nicht unterstützt.

NUnit DirectTrustReport, PublishedMeterEvidenceTests, CborRetainsAll34SignificantUncertaintyDigits. V4 full-session-ctr-ev.json, Unix epoch, 120 Wh, k = 2, alignment 1 Wh. Four independent 50 Wh contributions, 25 Wh cable and 1 Wh alignment give 10626 Wh², or 137712960000 J². The rounded display 742193.9369194550352366409243863638 J uses tag 44252 with tag 4 and a bignum mantissa. No System.Decimal conversion.

Windows exchange / Windows-Austausch, SHA-256 of canonical report JSON / des kanonischen Berichts. TS c96b5c0 b94ffaac071f9b16ed1862f458a654351dd4d37b16e34cad90e0923eff5836b8, .NET 4f40c68bf0e3abc3f752bd2a8dccaf8891011e6d12dc2d7a670e28599a503a9b. The only difference was /software/version. TS strict reproduction therefore returned false. Einzige Abweichung war /software/version, daher meldet TS bei strikter Reproduktion false.
