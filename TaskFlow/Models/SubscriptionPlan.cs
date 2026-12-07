using System.ComponentModel.DataAnnotations;

namespace TaskFlow.Models
{
    // A plan the SuperAdmin sells (Companies → Plans): limits and prices. Shared by all companies, so no CompanyId.
    public class SubscriptionPlan
    {
        public int Id { get; set; }

        [Required, MaxLength(50)]
        public string Name { get; set; } = "";

        // Null = unlimited.
        public int? MaxPeople { get; set; }
        public int? MaxProjects { get; set; }

        public decimal PriceMonthly { get; set; }
        public decimal PriceYearly { get; set; }

        // ISO code such as NPR or USD (default from Billing:DefaultCurrency).
        [Required, MaxLength(3)]
        public string Currency { get; set; } = "NPR";

        // Off = no longer offered to new companies; companies already on it keep it.
        public bool IsActive { get; set; } = true;
    }

    // A payment the SuperAdmin recorded (bank transfer, eSewa, cash...). It paid for PeriodFrom..PeriodTo.
    public class Payment
    {
        public int Id { get; set; }
        public int CompanyId { get; set; }

        public decimal Amount { get; set; }
        [Required, MaxLength(3)]
        public string Currency { get; set; } = "NPR";

        public DateTime PaidOn { get; set; }
        [MaxLength(30)]
        public string Method { get; set; } = "";
        [MaxLength(100)]
        public string? Reference { get; set; }

        public DateTime PeriodFrom { get; set; }
        public DateTime PeriodTo { get; set; }

        // As it was when paid, for the receipt.
        [MaxLength(50)]
        public string PlanName { get; set; } = "";
        [MaxLength(100)]
        public string RecordedBy { get; set; } = "";
        public DateTime CreatedDate { get; set; }

        public Company Company { get; set; } = null!;

        public string Number => $"TF-{Id:D5}";
    }
}
