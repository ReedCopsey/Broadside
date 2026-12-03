using System.Globalization;
using Broadside;
using Broadside.Forms;
using Broadside.Layout.Flow;
using Broadside.Layout.Flow.Units;
using Broadside.Samples;

Sample.Start("MailMerge");

IReadOnlyList<Customer> customers = Customer.ReadCsv("customers.csv");
WriteFormTemplate();

MergeInvoices(customers);
MergeForms(customers);
FillOneFilePerCustomer(customers);
Sample.Finish();

static void MergeInvoices(IReadOnlyList<Customer> customers)
{
    #region code-merge
    // Run the template once per record. Each document is appended to the first and released at once, so the run holds two at a time.
    using PdfDocument merged = Templates.Invoice(customers[0]);
    foreach (Customer customer in customers.Skip(1))
    {
        using PdfDocument invoice = Templates.Invoice(customer);
        merged.AppendPages(invoice);
    }

    merged.Save("invoices.pdf");
    #endregion

    using PdfDocument reopened = PdfDocument.Open("invoices.pdf");
    Console.WriteLine($"invoices.pdf: {reopened.Pages.Count} pages");
    Sample.Expect(reopened.Pages.Count == customers.Count, "one invoice page per customer");
    Sample.Expect(reopened.Pages[1].ExtractText().Text.Contains("Grace Hopper", StringComparison.Ordinal), "the second page is the second customer's");
}

static void MergeForms(IReadOnlyList<Customer> customers)
{
    #region form-merge
    using PdfDocument template = PdfDocument.Open("renewal-form.pdf");

    // Each record maps the form's field names to values: text, a choice's export value or text, a check box's export value or Off.
    IEnumerable<IReadOnlyDictionary<string, string>> records = customers.Select(customer => new Dictionary<string, string>
    {
        ["name"] = customer.Name,
        ["city"] = customer.City,
        ["plan"] = customer.Plan,
        ["autopay"] = customer.AutoPay ? "Yes" : "Off",
    });

    // Flattened, the merged file has no fields: each record's values are page content.
    using PdfDocument merged = PdfFormMerge.Merge(template, records, new PdfFormMergeOptions().WithFlatten(true));
    merged.Save("renewal-forms.pdf");
    #endregion

    using PdfDocument reopened = PdfDocument.Open("renewal-forms.pdf");
    Console.WriteLine($"renewal-forms.pdf: {reopened.Pages.Count} pages, form: {reopened.AcroForm is not null}");
    Sample.Expect(reopened.Pages.Count == customers.Count && reopened.AcroForm is null, "one flattened page per customer");
    Sample.Expect(reopened.Pages[2].ExtractText().Text.Contains("Katherine Johnson", StringComparison.Ordinal), "the third page shows the third customer");
}

static void FillOneFilePerCustomer(IReadOnlyList<Customer> customers)
{
    #region form-fill
    using PdfDocument template = PdfDocument.Open("renewal-form.pdf");
    IEnumerable<IReadOnlyDictionary<string, string>> records = customers.Select(customer => new Dictionary<string, string>
    {
        ["name"] = customer.Name,
        ["plan"] = customer.Plan,
    });

    // Fill makes each copy as the loop reaches it; save and dispose it there, and a run of any size holds one copy at a time.
    int index = 0;
    foreach (PdfDocument copy in PdfFormMerge.Fill(template, records))
    {
        using (copy)
        {
            copy.Save($"renewal-{customers[index++].Number}.pdf");
        }
    }
    #endregion

    using PdfDocument second = PdfDocument.Open($"renewal-{customers[1].Number}.pdf");
    var plan = (PdfComboBoxField)second.AcroForm!.FindField("plan")!;
    Console.WriteLine($"renewal-{customers[1].Number}.pdf: plan {plan.Values[0]}");
    Sample.Expect(plan.Values is ["Basic"], "the second customer's copy is filled and still fillable");
}

// The form template. Usually it comes from a form designer as a file; here the builder makes it.
static void WriteFormTemplate()
{
    using PdfDocument form = PdfDocument.Create(doc => doc
        .WithTitle("Subscription renewal")
        .WithLanguage("en-US")
        .Content(c =>
        {
            c.Heading(1, "Subscription renewal");
            c.TextField("name", "Name").Width(90.Mm);
            c.TextField("city", "City").Width(90.Mm);
            c.ComboBox("plan", "Plan", ["Basic", "Pro"]).Value("Basic");
            c.CheckBox("autopay", "Renew automatically");
        }));
    form.Save("renewal-form.pdf");
}

#region code-template
/// <summary>Templates are methods: a data record in, a document out.</summary>
internal static class Templates
{
    public static PdfDocument Invoice(Customer customer) => PdfDocument.Create(doc => doc
        .WithTitle($"Invoice {customer.Number}")
        .WithLanguage("en-US")
        .Content(c =>
        {
            c.Heading(1, $"Invoice {customer.Number}");
            c.Paragraph(customer.Name).Bold();
            c.Paragraph(customer.City);
            c.Table(t =>
            {
                t.Columns(ColumnWidth.Proportional(1), 30.Mm);
                t.Header(h =>
                {
                    h.Cell("Description");
                    h.Cell("Amount").AlignRight();
                });
                t.Row(r =>
                {
                    r.Cell($"{customer.Plan} plan, one year");
                    r.Cell("$" + customer.Amount.ToString("0.00", CultureInfo.InvariantCulture)).AlignRight();
                });
            }).SpaceBefore(6.Mm);
            if (customer.AutoPay)
            {
                c.Paragraph("Paid automatically; no action is needed.");
            }
        }));
}
#endregion

/// <summary>A row of customers.csv.</summary>
internal sealed record Customer(string Number, string Name, string City, string Plan, decimal Amount, bool AutoPay)
{
    /// <summary>Reads the file: a header line, then one customer per line, fields separated by commas (none quoted).</summary>
    public static IReadOnlyList<Customer> ReadCsv(string path) =>
    [
        .. File.ReadLines(path).Skip(1).Where(static line => line.Length > 0).Select(static line => line.Split(',')).Select(static f =>
            new Customer(f[0], f[1], f[2], f[3], decimal.Parse(f[4], CultureInfo.InvariantCulture), f[5] == "Yes")),
    ];
}
