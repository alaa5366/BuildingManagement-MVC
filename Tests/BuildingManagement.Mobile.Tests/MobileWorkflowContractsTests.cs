using System.Net.Http.Json;
using System.Text.Json;
using BuildingManagement.Mobile.Contracts;
using Xunit;

namespace BuildingManagement.Mobile.Tests;

public sealed class MobileWorkflowContractsTests
{
    [Fact]
    public void Apartment_access_contracts_round_trip_without_losing_security_options()
    {
        var quick = new MobileQuickQrRequest(30, true, 1);
        var recovery = new MobileApartmentRecoveryQrResponse("Building", 12, "01000000000",
            "https://example.invalid/q", "https://wa.me/1", "cXItcG5n", 15);
        var welcome = new MobileApartmentWelcomeResponse("Building", "B-1", 12, "01000000000",
            "Floor 1", "https://example.invalid/q", "Welcome", "https://wa.me/1", "cXItcG5n", 24);

        Assert.True(quick.OneTime);
        Assert.Equal(1, quick.MaxUses);
        Assert.Equal(15, recovery.ExpiresInMinutes);
        Assert.Equal(12, welcome.ApartmentNumber);
        Assert.Equal(24, welcome.ValidityHours);
        Assert.NotNull(JsonSerializer.Deserialize<MobileApartmentWelcomeResponse>(
            JsonSerializer.Serialize(welcome)));
    }

    [Fact]
    public void Receipt_ocr_contract_keeps_suggestions_separate_from_payment_approval()
    {
        var response = new MobileReceiptParseResponse(true, 1250.50m, "Bank transfer",
            "pending_review", "REF-123", "2026-12-29", "Review the suggestion", "raw text");

        Assert.True(response.Success);
        Assert.Equal(1250.50m, response.Amount);
        Assert.Equal("pending_review", response.Status);
        Assert.NotEqual("approved", response.Status);
    }

    [Fact]
    public void WhatsApp_contracts_include_apartments_and_draft_status()
    {
        var page = new MobileWhatsAppPageResponse(
            [new MobileWhatsAppTemplateDto("welcome", "Welcome", "Hello", true)],
            [new MobileWhatsAppApartmentDto("apt-12", 12, "Resident")]);
        var save = new MobileWhatsAppSaveTemplateRequest("Reminder", "Due date");
        var generate = new MobileWhatsAppGenerateRequest("apt-12", "welcome");
        var result = new MobileWhatsAppGenerateResponse("Welcome", 12, "Hello",
            "https://wa.me/1", "draft_ready");

        Assert.Single(page.Templates);
        Assert.Equal(12, Assert.Single(page.Apartments!).Number);
        Assert.Equal("Reminder", save.Name);
        Assert.Equal("welcome", generate.TemplateId);
        Assert.Equal("draft_ready", result.DeliveryStatus);
    }

    [Fact]
    public void Invoice_qr_and_whatsapp_contracts_expose_signed_verification_and_draft()
    {
        var qr = new MobileIssuedInvoiceQrResponse(
            "https://example.invalid/Invoice/Verify?invoiceNo=INV-1&signature=signed", "cXItcG5n");
        var request = new MobileInvoiceWhatsAppRequest("apt-12", "2026-12");
        var response = new MobileInvoiceWhatsAppResponse("INV-1", 12, "Invoice", "https://wa.me/1", "draft_ready");

        Assert.Contains("signature=", qr.VerificationUrl);
        Assert.Equal("2026-12", request.Month);
        Assert.Equal("INV-1", response.InvoiceNumber);
        Assert.Equal("draft_ready", response.DeliveryStatus);
    }
}
