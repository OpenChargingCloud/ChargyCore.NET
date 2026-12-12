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
