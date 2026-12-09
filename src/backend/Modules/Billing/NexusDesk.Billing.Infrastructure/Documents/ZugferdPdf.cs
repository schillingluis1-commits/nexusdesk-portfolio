using QuestPDF.Fluent;

namespace NexusDesk.Billing.Infrastructure.Documents;

/// <summary>
/// Makes a ZUGFeRD 2 / Factur-X hybrid invoice: a PDF/A-3 for people with the EN 16931 XML for software attached as
/// factur-x.xml, announced in the PDF's XMP metadata. Both parts say the same; the XML is the legally relevant one.
/// </summary>
internal static class ZugferdPdf
{
    public const string AttachmentName = "factur-x.xml";

    // XMP: the Factur-X properties plus the PDF/A extension schema that declares them (PDF/A allows only declared properties).
    private const string Metadata = """
        <rdf:Description xmlns:fx="urn:factur-x:pdfa:CrossIndustryDocument:invoice:1p0#" rdf:about="">
          <fx:DocumentType>INVOICE</fx:DocumentType>
          <fx:DocumentFileName>factur-x.xml</fx:DocumentFileName>
          <fx:Version>1.0</fx:Version>
          <fx:ConformanceLevel>EN 16931</fx:ConformanceLevel>
        </rdf:Description>
        <rdf:Description xmlns:pdfaExtension="http://www.aiim.org/pdfa/ns/extension/" xmlns:pdfaSchema="http://www.aiim.org/pdfa/ns/schema#" xmlns:pdfaProperty="http://www.aiim.org/pdfa/ns/property#" rdf:about="">
          <pdfaExtension:schemas>
            <rdf:Bag>
              <rdf:li rdf:parseType="Resource">
                <pdfaSchema:schema>Factur-X PDFA Extension Schema</pdfaSchema:schema>
                <pdfaSchema:namespaceURI>urn:factur-x:pdfa:CrossIndustryDocument:invoice:1p0#</pdfaSchema:namespaceURI>
                <pdfaSchema:prefix>fx</pdfaSchema:prefix>
                <pdfaSchema:property>
                  <rdf:Seq>
                    <rdf:li rdf:parseType="Resource">
                      <pdfaProperty:name>DocumentFileName</pdfaProperty:name>
                      <pdfaProperty:valueType>Text</pdfaProperty:valueType>
                      <pdfaProperty:category>external</pdfaProperty:category>
                      <pdfaProperty:description>The name of the embedded XML document</pdfaProperty:description>
                    </rdf:li>
                    <rdf:li rdf:parseType="Resource">
                      <pdfaProperty:name>DocumentType</pdfaProperty:name>
                      <pdfaProperty:valueType>Text</pdfaProperty:valueType>
                      <pdfaProperty:category>external</pdfaProperty:category>
                      <pdfaProperty:description>The type of the hybrid document in capital letters, e.g. INVOICE or ORDER</pdfaProperty:description>
                    </rdf:li>
                    <rdf:li rdf:parseType="Resource">
                      <pdfaProperty:name>Version</pdfaProperty:name>
                      <pdfaProperty:valueType>Text</pdfaProperty:valueType>
                      <pdfaProperty:category>external</pdfaProperty:category>
                      <pdfaProperty:description>The actual version of the standard applying to the embedded XML document</pdfaProperty:description>
                    </rdf:li>
                    <rdf:li rdf:parseType="Resource">
                      <pdfaProperty:name>ConformanceLevel</pdfaProperty:name>
                      <pdfaProperty:valueType>Text</pdfaProperty:valueType>
                      <pdfaProperty:category>external</pdfaProperty:category>
                      <pdfaProperty:description>The conformance level of the embedded XML document</pdfaProperty:description>
                    </rdf:li>
                  </rdf:Seq>
                </pdfaSchema:property>
              </rdf:li>
            </rdf:Bag>
          </pdfaExtension:schemas>
        </rdf:Description>
        """;

    /// <param name="pdfA3">An invoice rendered as PDF/A-3b.</param>
    /// <param name="xml">Its EN 16931 CII XML.</param>
    /// <param name="createdAt">Stored as the attachment's dates, so the file only depends on the invoice.</param>
    public static byte[] Combine(byte[] pdfA3, byte[] xml, DateTimeOffset createdAt)
    {
        // DocumentOperation (qpdf) works on files: use a private temporary folder and always remove it.
        var folder = Directory.CreateTempSubdirectory("nexusdesk-zugferd-");
        try
        {
            var pdfPath = Path.Combine(folder.FullName, "invoice.pdf");
            var xmlPath = Path.Combine(folder.FullName, AttachmentName);
            var outputPath = Path.Combine(folder.FullName, "zugferd.pdf");
            File.WriteAllBytes(pdfPath, pdfA3);
            File.WriteAllBytes(xmlPath, xml);

            DocumentOperation
                .LoadFile(pdfPath)
                .AddAttachment(new DocumentOperation.DocumentAttachment
                {
                    Key = "factur-zugferd",
                    FilePath = xmlPath,
                    AttachmentName = AttachmentName,
                    MimeType = "text/xml",
                    Description = "Factur-X/ZUGFeRD invoice (EN 16931)",
                    Relationship = DocumentOperation.DocumentAttachmentRelationship.Alternative,
                    CreationDate = createdAt.UtcDateTime,
                    ModificationDate = createdAt.UtcDateTime,
                })
                .ExtendMetadata(Metadata)
                .Save(outputPath);

            return File.ReadAllBytes(outputPath);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}
