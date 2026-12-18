using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Communications;
using ProtectYou.Domain.RepairerNetwork;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Infrastructure.Seeding;

/// <summary>
/// The fixed data of the demo seed (design.md Seed outline "Users", "Reference" and "Reference seed of T3.04"; HLD-6.12,
/// FR-129, DOM-43, DOM-59). Every id is a fixed constant, so a reseed produces the same ids and a token issued before a
/// reseed still names an existing user (Security "Token", SEC-10). Every name, registration and address is invented and
/// plainly fictional. Seeded names are data, not resource text (HLD-6.15); the seed stores codes only (no labels).
/// </summary>
/// <remarks>
/// Amounts are whole currency units; <see cref="DemoSeeder"/> takes each policy's currency from the market's configured
/// currency and checks every amount against that currency's configured minor units (never hard-coded decimals). The
/// base-policy figures are the insurance-domain-expert's (design.md "Base-policy figures of the T3.04 reference seed").
/// The claims (<see cref="Claims"/>) are the Seed outline rows of T4.01 and T4.02. Each claim is made under its market's
/// base policy of its line, or under a scenario policy (<see cref="ScenarioPolicies"/>) when it names one, and is taken
/// to its state by the aggregate methods in <see cref="SeedClaim.Steps"/>.
/// </remarks>
internal static class SeedScenarioCatalogue
{
    /// <summary>Days between a base policy's inception and the seed's business today (cover runs for one year).</summary>
    public const int BasePolicyInceptionDaysAgo = 180;

    /// <summary>Days between the expiry date of the expired UK motor scenario policy and the seed's business today.</summary>
    public const int ExpiredScenarioPolicyDaysAgo = 40;

    /// <summary>Id of the expired UK motor scenario policy (kind 3, item 3).</summary>
    public static readonly Guid ExpiredUkMotorPolicyId = Id(3, 1, 3);

    /// <summary>Seeded user <c>adjuster.a</c>.</summary>
    public static readonly SeedUser AdjusterA = new(new Guid("5eed0001-0000-4000-8000-000000000001"), "adjuster.a", "Adjuster A", Role.Adjuster);

    /// <summary>Seeded user <c>adjuster.b</c>.</summary>
    public static readonly SeedUser AdjusterB = new(new Guid("5eed0001-0000-4000-8000-000000000002"), "adjuster.b", "Adjuster B", Role.Adjuster);

    /// <summary>Seeded user <c>manager</c>.</summary>
    public static readonly SeedUser Manager = new(new Guid("5eed0001-0000-4000-8000-000000000003"), "manager", "Manager", Role.Manager);

    /// <summary>The three seeded staff users (display names as ui-spec "User menu" writes them).</summary>
    public static IReadOnlyList<SeedUser> Users { get; } = [AdjusterA, AdjusterB, Manager];

    /// <summary>The reference data of each of the six configured markets.</summary>
    public static IReadOnlyList<SeedMarket> Markets { get; } =
    [
        new(
            "UK",
            new SeedRepairer(Id(4, 1, 1), "Northside Motors"),
            new SeedRepairer(Id(4, 1, 2), "Hollybrook Property Repairs"),
            [
                new SeedVendor(Id(5, 1, 1), "Fenwick Lane Surveyors", VendorType.Surveyor),
                new SeedVendor(Id(5, 1, 2), "Ashgrove Loss Assessors", VendorType.Assessor),
                new SeedVendor(Id(5, 1, 3), "Pemberly & Croft Solicitors", VendorType.Legal),
            ],
            new SeedPolicy(Id(3, 1, 1), "UK-POL-MOT-000001", Id(2, 1, 1), "Harriet Fenmore", Excess: 500m, SumInsured: null, Registration: "NX21 QPL", Make: "Arventa", Model: "Lumen 1.4", Address: null),
            new SeedPolicy(Id(3, 1, 2), "UK-POL-PRP-000001", Id(2, 1, 2), "Oliver Brackenridge", Excess: 250m, SumInsured: 250_000m, Registration: null, Make: null, Model: null, Address: "12 Larkspur Close, Westmere, WM4 7QZ")),
        new(
            "IE",
            new SeedRepairer(Id(4, 2, 1), "Liffeyvale Motor Works"),
            new SeedRepairer(Id(4, 2, 2), "Glenmore Building Services"),
            [
                new SeedVendor(Id(5, 2, 1), "Corrib Survey Partners", VendorType.Surveyor),
                new SeedVendor(Id(5, 2, 2), "Slaneyford Assessors", VendorType.Assessor),
                new SeedVendor(Id(5, 2, 3), "Dunleary & Moran Legal", VendorType.Legal),
            ],
            new SeedPolicy(Id(3, 2, 1), "IE-POL-MOT-000001", Id(2, 2, 1), "Aoife Kilbride", Excess: 400m, SumInsured: null, Registration: "221-KX-4821", Make: "Arventa", Model: "Ostra Estate", Address: null),
            new SeedPolicy(Id(3, 2, 2), "IE-POL-PRP-000001", Id(2, 2, 2), "Ciaran Dunmore", Excess: 250m, SumInsured: 300_000m, Registration: null, Make: null, Model: null, Address: "4 Rowan Terrace, Ballyreen, Co. Westlough")),
        new(
            "FR",
            new SeedRepairer(Id(4, 3, 1), "Garage du Pont Vert"),
            new SeedRepairer(Id(4, 3, 2), "Atelier Habitat Solene"),
            [
                new SeedVendor(Id(5, 3, 1), "Cabinet Expertise Valmont", VendorType.Surveyor),
                new SeedVendor(Id(5, 3, 2), "Bureau d'Evaluation Lisiere", VendorType.Assessor),
                new SeedVendor(Id(5, 3, 3), "Maitre Ardenne Avocats", VendorType.Legal),
            ],
            new SeedPolicy(Id(3, 3, 1), "FR-POL-MOT-000001", Id(2, 3, 1), "Camille Verlaine-Roux", Excess: 300m, SumInsured: null, Registration: "KV-482-TZ", Make: "Norvelle", Model: "Cite 1.2", Address: null),
            new SeedPolicy(Id(3, 3, 2), "FR-POL-PRP-000001", Id(2, 3, 2), "Julien Marchetaux", Excess: 200m, SumInsured: 250_000m, Registration: null, Make: null, Model: null, Address: "8 rue des Tilleuls Bleus, 99410 Saint-Aubrac")),
        new(
            "AU",
            new SeedRepairer(Id(4, 4, 1), "Bayside Panel and Paint"),
            new SeedRepairer(Id(4, 4, 2), "Southwind Builders"),
            [
                new SeedVendor(Id(5, 4, 1), "Coralbank Surveying", VendorType.Surveyor),
                new SeedVendor(Id(5, 4, 2), "Ironbark Loss Assessing", VendorType.Assessor),
                new SeedVendor(Id(5, 4, 3), "Tallowood Legal", VendorType.Legal),
            ],
            new SeedPolicy(Id(3, 4, 1), "AU-POL-MOT-000001", Id(2, 4, 1), "Mia Torrensby", Excess: 600m, SumInsured: null, Registration: "1XQ-7ZK", Make: "Kestara", Model: "Bilby Ute", Address: null),
            new SeedPolicy(Id(3, 4, 2), "AU-POL-PRP-000001", Id(2, 4, 2), "Lachlan Wattleford", Excess: 500m, SumInsured: 600_000m, Registration: null, Make: null, Model: null, Address: "27 Banksia Parade, Kooralong VIC 3999")),
        new(
            "US",
            new SeedRepairer(Id(4, 5, 1), "Riverbend Auto Body"),
            new SeedRepairer(Id(4, 5, 2), "Maple Hollow Restoration"),
            [
                new SeedVendor(Id(5, 5, 1), "Clearwater Field Surveys", VendorType.Surveyor),
                new SeedVendor(Id(5, 5, 2), "Granite Ridge Adjusting", VendorType.Assessor),
                new SeedVendor(Id(5, 5, 3), "Hartwell & Lowry LLP", VendorType.Legal),
            ],
            new SeedPolicy(Id(3, 5, 1), "US-POL-MOT-000001", Id(2, 5, 1), "Jordan Whitlocke", Excess: 500m, SumInsured: null, Registration: "8QZK417", Make: "Kestara", Model: "Prairie LX", Address: null),
            new SeedPolicy(Id(3, 5, 2), "US-POL-PRP-000001", Id(2, 5, 2), "Avery Kingsbury", Excess: 1_000m, SumInsured: 350_000m, Registration: null, Make: null, Model: null, Address: "415 Juniper Hollow Road, Fairhaven, ZZ 00099")),
        new(
            "IN",
            new SeedRepairer(Id(4, 6, 1), "Lotuspath Motors Service Centre"),
            new SeedRepairer(Id(4, 6, 2), "Sahyagiri Home Repairs"),
            [
                new SeedVendor(Id(5, 6, 1), "Narmadavale Surveyors", VendorType.Surveyor),
                new SeedVendor(Id(5, 6, 2), "Deccanstone Loss Assessors", VendorType.Assessor),
                new SeedVendor(Id(5, 6, 3), "Iyengar Rao Legal Associates", VendorType.Legal),
            ],
            new SeedPolicy(Id(3, 6, 1), "IN-POL-MOT-000001", Id(2, 6, 1), "Ananya Varadkar", Excess: 5_000m, SumInsured: null, Registration: "ZZ 09 QX 4417", Make: "Norvelle", Model: "Sarang 1.2", Address: null),
            new SeedPolicy(Id(3, 6, 2), "IN-POL-PRP-000001", Id(2, 6, 2), "Rohan Mehtani", Excess: 10_000m, SumInsured: 5_000_000m, Registration: null, Make: null, Model: null, Address: "Flat 7B, Gulmohar Residency, Lakeview Road, Navapur 999001")),
    ];

    /// <summary>
    /// The seeded claims (design.md Seed outline). T4.01: UK-MOT-000123, UK-MOT-000124, UK-MOT-000101, UK-MOT-000150,
    /// UK-MOT-000131, UK-PRP-000144, AU-PRP-000140, US-PRP-000160, FR-PRP-000210, IN-PRP-000301, IN-MOT-000201,
    /// IN-MOT-000202, AU-MOT-000123. T4.02: IE-MOT-000170, IE-MOT-000177, UK-MOT-000180 (H50), UK-MOT-000190,
    /// UK-MOT-000192 then UK-MOT-000191 (the original before its duplicate), UK-PRP-000195, IE-PRP-000196 and the
    /// "further claims" UK-MOT-000182…UK-MOT-000189 and UK-PRP-000186. Where an AC names a claim or a figure, its values
    /// govern. Every claim past <c>Lodged</c> has an <c>Initial</c> Indemnity reserve except IE-MOT-000177 ("no reserve
    /// set", FR-132). Instants are relative to the seed's now, dates of loss and follow-up dates to the market's business
    /// today (FR-130).
    /// </summary>
    public static IReadOnlyList<SeedClaim> Claims { get; } =
    [
        // AC-34.x, AC-36.x: Approved, excess GBP 500.00 untouched, Indemnity reserve GBP 3,000.00, nothing paid.
        new(
            "UK-MOT-000123",
            "UK",
            LineOfBusiness.Motor,
            new SeedClaimant(Id(6, 1, 1), "Eleanor Whitcombe", "+44 7700 900123", "eleanor.whitcombe@example.com", "3 Thornfield Mews, Westmere, WM2 8LR"),
            "Hit from behind while waiting at a junction; rear bumper and boot lid damaged.",
            "Junction of Mill Lane and Station Road, Westmere",
            LossDaysAgo: 12,
            ReportedAgo: Ago(11),
            [
                new SeedPickUp(Ago(10, 20), AdjusterA),
                new SeedSetReserve(Ago(10, 18), AdjusterA, CostType.Indemnity, 3_000m, "Initial estimate from the repairer's photos of the rear damage."),
                new SeedApprove(Ago(7), AdjusterA),
            ]),

        // AC-22.x: open claim on the same policy as UK-MOT-000123, the same collision reported again.
        new(
            "UK-MOT-000124",
            "UK",
            LineOfBusiness.Motor,
            new SeedClaimant(Id(6, 1, 2), "Eleanor Whitcombe", "+44 7700 900123", "eleanor.whitcombe@example.com", "3 Thornfield Mews, Westmere, WM2 8LR"),
            "Rear bumper damaged by another car at a junction.",
            "Mill Lane, Westmere",
            LossDaysAgo: 12,
            ReportedAgo: Ago(9),
            [
                new SeedPickUp(Ago(8, 22), AdjusterA),
                new SeedSetReserve(Ago(8, 21), AdjusterA, CostType.Indemnity, 2_500m, "Initial estimate pending the repairer's inspection."),
            ]),

        // AC-24.1…24.5: Closed Settled by adjuster.a; Indemnity reserve and paid GBP 1,800.00 (gross 2,300.00 less the
        // whole GBP 500.00 excess), Expense reserve and paid GBP 250.00.
        new(
            "UK-MOT-000101",
            "UK",
            LineOfBusiness.Motor,
            new SeedClaimant(Id(6, 1, 3), "Thomas Ashdown-Pryce", "+44 7700 900456", "thomas.ashdown-pryce@example.com", "17 Quillery Road, Westmere, WM5 2DN"),
            "Front wing and headlamp damaged when another driver reversed into the car.",
            "Westmere retail park car park",
            LossDaysAgo: 62,
            ReportedAgo: Ago(60),
            [
                new SeedPickUp(Ago(59, 20), AdjusterA),
                new SeedSetReserve(Ago(59, 18), AdjusterA, CostType.Indemnity, 1_800m, "Repair estimate received from the claimant's garage."),
                new SeedSetReserve(Ago(58), AdjusterA, CostType.Expense, 250m, "Surveyor instructed to confirm the repair estimate."),
                new SeedApprove(Ago(50), AdjusterA),
                new SeedRequestPayment(Ago(45), AdjusterA, CostType.Indemnity, SeedParty.Claimant, 2_300m, Label: null),
                new SeedSendPayment(Ago(44), AdjusterA, PaymentNumber: 1),
                new SeedRequestPayment(Ago(40), AdjusterA, CostType.Expense, SeedParty.Surveyor, 250m, ExpenseLabel.Surveyor),
                new SeedSendPayment(Ago(39), AdjusterA, PaymentNumber: 2),
                new SeedClose(Ago(35), AdjusterA, ClosureOutcome.Settled, ReasonText: null),
            ]),

        // Lodged, unassigned, reported 72 hours ago (pick-up overdue); excess untouched (SME-08).
        new(
            "UK-MOT-000150",
            "UK",
            LineOfBusiness.Motor,
            new SeedClaimant(Id(6, 1, 4), "Gemma Larkfield", "+44 7700 900789", "gemma.larkfield@example.com", "9 Brambledown Court, Westmere, WM3 6HT"),
            "Windscreen and bonnet damaged by a falling branch during high winds.",
            "Orchard Way, Westmere",
            LossDaysAgo: 4,
            ReportedAgo: Ago(3),
            []),

        // AwaitingInformation with the follow-up date yesterday (follow-up overdue).
        new(
            "UK-MOT-000131",
            "UK",
            LineOfBusiness.Motor,
            new SeedClaimant(Id(6, 1, 5), "Daniel Fernleigh", "+44 7700 900321", "daniel.fernleigh@example.com", "41 Kestrel Rise, Westmere, WM6 1PA"),
            "Side panels scraped by a delivery van in a narrow street.",
            "Chapel Street, Westmere",
            LossDaysAgo: 14,
            ReportedAgo: Ago(12),
            [
                new SeedPickUp(Ago(11, 20), AdjusterA),
                new SeedSetReserve(Ago(11, 18), AdjusterA, CostType.Indemnity, 1_200m, "Initial estimate from the claimant's description of the damage."),
                new SeedAskForInformation(Ago(6), AdjusterA, "Waiting for the claimant's repair estimate and photos of the damage.", FollowUpDaysFromToday: -1),
            ]),

        // Closed (Settled) with adjuster.a as assignee; the contractor's reply came in after the close (reply owed).
        new(
            "UK-PRP-000144",
            "UK",
            LineOfBusiness.Property,
            new SeedClaimant(Id(6, 1, 6), "Oliver Brackenridge", "+44 7700 900654", "oliver.brackenridge@example.com", "12 Larkspur Close, Westmere, WM4 7QZ"),
            "Water leak from the upstairs bathroom damaged the kitchen ceiling.",
            "12 Larkspur Close, Westmere, WM4 7QZ",
            LossDaysAgo: 42,
            ReportedAgo: Ago(40),
            [
                new SeedPickUp(Ago(39, 20), AdjusterA),
                new SeedSetReserve(Ago(39, 18), AdjusterA, CostType.Indemnity, 2_000m, "Estimate for the kitchen ceiling repair and redecoration."),
                new SeedRepairerMessage(Ago(38), AdjusterA, MessageDirection.Outbound, SeedParty.PropertyContractor, "Please inspect the kitchen ceiling and send us a quote for the repair."),
                new SeedApprove(Ago(30), AdjusterA),
                new SeedRequestPayment(Ago(25), AdjusterA, CostType.Indemnity, SeedParty.PropertyContractor, 2_000m, Label: null),
                new SeedSendPayment(Ago(24), AdjusterA, PaymentNumber: 1),
                new SeedClose(Ago(20), AdjusterA, ClosureOutcome.Settled, ReasonText: null),
                new SeedRepairerMessage(Ago(2), AdjusterA, MessageDirection.Inbound, SeedParty.PropertyContractor, "The ceiling paint has cracked again since the repair. Can we arrange a return visit?"),
            ]),

        // One open claim per further currency, for totals and formatting (AUD, USD, EUR).
        new(
            "AU-PRP-000140",
            "AU",
            LineOfBusiness.Property,
            new SeedClaimant(Id(6, 4, 1), "Lachlan Wattleford", "+61 491 570 156", "lachlan.wattleford@example.com", "27 Banksia Parade, Kooralong VIC 3999"),
            "Storm damage to roof tiles and guttering.",
            "27 Banksia Parade, Kooralong VIC 3999",
            LossDaysAgo: 17,
            ReportedAgo: Ago(15),
            [
                new SeedPickUp(Ago(14, 20), AdjusterB),
                new SeedSetReserve(Ago(14, 18), AdjusterB, CostType.Indemnity, 18_750.50m, "Builder's estimate for the roof and gutter repairs."),
                new SeedSetReserve(Ago(14, 17), AdjusterB, CostType.Expense, 1_320m, "Roof surveyor to confirm the extent of the storm damage."),
            ]),
        new(
            "US-PRP-000160",
            "US",
            LineOfBusiness.Property,
            new SeedClaimant(Id(6, 5, 1), "Avery Kingsbury", "+1 202 555 0143", "avery.kingsbury@example.com", "415 Juniper Hollow Road, Fairhaven, ZZ 00099"),
            "Kitchen fire damaged the cabinets, worktops and appliances.",
            "415 Juniper Hollow Road, Fairhaven, ZZ 00099",
            LossDaysAgo: 21,
            ReportedAgo: Ago(20),
            [
                new SeedPickUp(Ago(19, 20), AdjusterB),
                new SeedSetReserve(Ago(19, 18), AdjusterB, CostType.Indemnity, 24_600.75m, "Contractor's estimate for the kitchen rebuild."),
                new SeedSetReserve(Ago(19, 17), AdjusterB, CostType.Expense, 2_150m, "Fire assessor instructed to report on the cause and damage."),
            ]),
        new(
            "FR-PRP-000210",
            "FR",
            LineOfBusiness.Property,
            new SeedClaimant(Id(6, 3, 1), "Julien Marchetaux", "+33 6 39 98 12 34", "julien.marchetaux@example.com", "8 rue des Tilleuls Bleus, 99410 Saint-Aubrac"),
            "Hail broke two skylights and soaked the attic flooring.",
            "8 rue des Tilleuls Bleus, 99410 Saint-Aubrac",
            LossDaysAgo: 9,
            ReportedAgo: Ago(8),
            [
                new SeedPickUp(Ago(7, 20), AdjusterA),
                new SeedSetReserve(Ago(7, 18), AdjusterA, CostType.Indemnity, 7_480m, "Estimate for the skylights and the attic floor."),
            ]),

        // INR grouping (Indemnity reserve INR 1,25,000.00).
        new(
            "IN-PRP-000301",
            "IN",
            LineOfBusiness.Property,
            new SeedClaimant(Id(6, 6, 1), "Rohan Mehtani", "+91 00000 01234", "rohan.mehtani@example.com", "Flat 7B, Gulmohar Residency, Lakeview Road, Navapur 999001"),
            "Flooding in the ground-floor flat damaged the flooring and furniture.",
            "Flat 7B, Gulmohar Residency, Lakeview Road, Navapur 999001",
            LossDaysAgo: 20,
            ReportedAgo: Ago(18),
            [
                new SeedPickUp(Ago(17, 20), AdjusterB),
                new SeedSetReserve(Ago(17, 18), AdjusterB, CostType.Indemnity, 125_000m, "Contractor's estimate for the flooring and furniture."),
                new SeedSetReserve(Ago(17, 17), AdjusterB, CostType.Expense, 12_500m, "Surveyor to assess the flood damage."),
            ]),

        // AC-69.1: Indemnity reserve INR 46,000.00 + excess INR 5,000.00 is above INR 50,000.00 (advisory).
        new(
            "IN-MOT-000201",
            "IN",
            LineOfBusiness.Motor,
            new SeedClaimant(Id(6, 6, 2), "Vikram Seshadrinath", "+91 00000 05678", "vikram.seshadrinath@example.com", "22 Champak Lane, Navapur 999004"),
            "Collision with a two-wheeler; front grille, bumper and headlamp damaged.",
            "Ring Road flyover, Navapur",
            LossDaysAgo: 7,
            ReportedAgo: Ago(6),
            [
                new SeedPickUp(Ago(5, 20), AdjusterA),
                new SeedSetReserve(Ago(5, 18), AdjusterA, CostType.Indemnity, 46_000m, "Service centre estimate for the front-end repairs."),
            ]),

        // AC-69.2: Indemnity reserve INR 45,000.00 + excess INR 5,000.00 is exactly INR 50,000.00 (no advisory).
        new(
            "IN-MOT-000202",
            "IN",
            LineOfBusiness.Motor,
            new SeedClaimant(Id(6, 6, 3), "Meera Kothandapani", "+91 00000 09012", "meera.kothandapani@example.com", "5 Neem Street, Navapur 999007"),
            "Rear door dented by an auto-rickshaw in slow traffic.",
            "Market Road, Navapur",
            LossDaysAgo: 6,
            ReportedAgo: Ago(5),
            [
                new SeedPickUp(Ago(4, 20), AdjusterB),
                new SeedSetReserve(Ago(4, 18), AdjusterB, CostType.Indemnity, 45_000m, "Service centre estimate for the rear door repair."),
            ]),

        // AC-35.1: InAssessment, Expense reserve AUD 1,250.00, policy excess AUD 600.00 (the AU motor base policy).
        new(
            "AU-MOT-000123",
            "AU",
            LineOfBusiness.Motor,
            new SeedClaimant(Id(6, 4, 2), "Jack Merriwether", "+61 491 570 110", "jack.merriwether@example.com", "6 Coolabah Street, Kooralong VIC 3999"),
            "Tray and tail lights damaged when backing into a loading dock.",
            "Kooralong industrial estate",
            LossDaysAgo: 11,
            ReportedAgo: Ago(10),
            [
                new SeedPickUp(Ago(9, 20), AdjusterA),
                new SeedSetReserve(Ago(9, 18), AdjusterA, CostType.Indemnity, 4_200m, "Panel shop estimate for the tray and lights."),
                new SeedSetReserve(Ago(9, 17), AdjusterA, CostType.Expense, 1_250m, "Surveyor to inspect the vehicle before repairs."),
            ]),

        // ---- T4.02 ----------------------------------------------------------------------------------------------

        // Closed Declined (Excluded) with its Declined letter, suitable for reopening ("A complaint overturned a decline").
        new(
            "IE-MOT-000170",
            "IE",
            LineOfBusiness.Motor,
            new SeedClaimant(Id(6, 2, 1), "Siobhan Carrowmore", "+353 00 000 1701", "siobhan.carrowmore@example.com", "11 Hazel Grove, Ballyreen, Co. Westlough"),
            "Front bumper and bonnet damaged in a collision while making a paid food delivery.",
            "Quay Street, Ballyreen",
            LossDaysAgo: 30,
            ReportedAgo: Ago(28),
            [
                new SeedPickUp(Ago(27, 20), AdjusterB),
                new SeedSetReserve(Ago(27, 18), AdjusterB, CostType.Indemnity, 3_200m, "Initial estimate from the garage's quote for the front-end repair."),
                new SeedClose(
                    Ago(21),
                    AdjusterB,
                    ClosureOutcome.Declined,
                    ReasonText: null,
                    DeclineReasonCode: "Excluded",
                    CustomerExplanation: "Your policy excludes damage that happens while the car is used for paid deliveries, and the car was making a paid delivery at the time."),
            ]),

        // InAssessment with no Indemnity reserve (the "no reserve set" flag; FR-132's one exception).
        new(
            "IE-MOT-000177",
            "IE",
            LineOfBusiness.Motor,
            new SeedClaimant(Id(6, 2, 2), "Padraig Ellisford", "+353 00 000 1772", "padraig.ellisford@example.com", "2 Mill Race Lane, Ballyreen, Co. Westlough"),
            "Wing mirror and driver's door scraped by a passing lorry.",
            "N99 bypass, Ballyreen",
            LossDaysAgo: 5,
            ReportedAgo: Ago(4),
            [
                new SeedPickUp(Ago(3, 20), AdjusterB),
            ]),

        // H50 (AC-18.5): a Settled claim reopened for a late invoice; Indemnity reserve and paid GBP 1,800.00 (gross
        // 2,300.00 less the GBP 500.00 excess), a new Expense reserve and no Indemnity movement since the reopen.
        new(
            "UK-MOT-000180",
            "UK",
            LineOfBusiness.Motor,
            new SeedClaimant(Id(6, 1, 7), "Rebecca Thornbury", "+44 7700 900180", "rebecca.thornbury@example.com", "5 Saddler's Walk, Westmere, WM7 3EB"),
            "Rear quarter panel crushed by a reversing van in a supermarket car park.",
            "Westmere superstore car park",
            LossDaysAgo: 72,
            ReportedAgo: Ago(70),
            [
                new SeedPickUp(Ago(69, 20), AdjusterA),
                new SeedSetReserve(Ago(69, 18), AdjusterA, CostType.Indemnity, 1_800m, "Repairer's estimate for the rear quarter panel."),
                new SeedApprove(Ago(60), AdjusterA),
                new SeedRequestPayment(Ago(55), AdjusterA, CostType.Indemnity, SeedParty.MotorRepairer, 2_300m, Label: null),
                new SeedSendPayment(Ago(54), AdjusterA, PaymentNumber: 1),
                new SeedClose(Ago(50), AdjusterA, ClosureOutcome.Settled, ReasonText: null),
                new SeedReopen(Ago(6), AdjusterA, "The surveyor's invoice for the final inspection arrived after the claim was closed."),
                new SeedSetReserve(Ago(5, 22), AdjusterA, CostType.Expense, 180m, "Late surveyor invoice for the final inspection of the repair."),
            ]),

        // Closed Withdrawn with its text (DOM-59 "each outcome").
        new(
            "UK-MOT-000190",
            "UK",
            LineOfBusiness.Motor,
            new SeedClaimant(Id(6, 1, 8), "Martin Coldridge", "+44 7700 900190", "martin.coldridge@example.com", "28 Weavers Row, Westmere, WM2 4JS"),
            "Alloy wheel and tyre damaged by a pothole.",
            "Hollins Road, Westmere",
            LossDaysAgo: 26,
            ReportedAgo: Ago(25),
            [
                new SeedPickUp(Ago(24, 20), AdjusterA),
                new SeedSetReserve(Ago(24, 18), AdjusterA, CostType.Indemnity, 900m, "Estimate for a replacement wheel and tyre."),
                new SeedClose(Ago(18), AdjusterA, ClosureOutcome.Withdrawn, "The claimant decided to pay for the repair privately and withdrew the claim."),
            ]),

        // The original of UK-MOT-000191, seeded first (code audit T4.01 follow-up (a)); open on the UK motor base policy.
        new(
            "UK-MOT-000192",
            "UK",
            LineOfBusiness.Motor,
            new SeedClaimant(Id(6, 1, 9), "Harriet Fenmore", "+44 7700 900192", "harriet.fenmore@example.com", "19 Copperbeech Avenue, Westmere, WM1 5RF"),
            "Nearside door dented by a shopping trolley blown across a car park.",
            "Westmere station car park",
            LossDaysAgo: 16,
            ReportedAgo: Ago(15),
            [
                new SeedPickUp(Ago(14, 20), AdjusterB),
                new SeedSetReserve(Ago(14, 18), AdjusterB, CostType.Indemnity, 650m, "Estimate for the dent repair and respray of the door."),
            ]),

        // Closed Duplicate of UK-MOT-000192 (same policy); 000192's history gets the DuplicateRecorded entry.
        new(
            "UK-MOT-000191",
            "UK",
            LineOfBusiness.Motor,
            new SeedClaimant(Id(6, 1, 10), "Harriet Fenmore", "+44 7700 900192", "harriet.fenmore@example.com", "19 Copperbeech Avenue, Westmere, WM1 5RF"),
            "Door dented in the station car park.",
            "Westmere station car park",
            LossDaysAgo: 16,
            ReportedAgo: Ago(13),
            [
                new SeedPickUp(Ago(12, 20), AdjusterB),
                new SeedSetReserve(Ago(12, 18), AdjusterB, CostType.Indemnity, 650m, "Initial estimate pending the check against earlier claims."),
                new SeedClose(
                    Ago(11),
                    AdjusterB,
                    ClosureOutcome.Duplicate,
                    "The same damage was already reported by the policyholder under an earlier claim.",
                    OriginalNumber: "UK-MOT-000192"),
            ]),

        // Open (InAssessment) with a Confirmed Expense payment to the surveyor (Expense paid on an open claim, DOM-82).
        new(
            "UK-PRP-000195",
            "UK",
            LineOfBusiness.Property,
            new SeedClaimant(Id(6, 1, 11), "Priya Ashcombe", "+44 7700 900195", "priya.ashcombe@example.com", "7 Juniper Gardens, Westmere, WM8 2TU"),
            "Subsidence cracks in the rear wall after a dry summer.",
            "7 Juniper Gardens, Westmere, WM8 2TU",
            LossDaysAgo: 35,
            ReportedAgo: Ago(33),
            [
                new SeedPickUp(Ago(32, 20), AdjusterA),
                new SeedSetReserve(Ago(32, 18), AdjusterA, CostType.Indemnity, 4_000m, "Initial estimate for underpinning and wall repairs."),
                new SeedSetReserve(Ago(32, 17), AdjusterA, CostType.Expense, 600m, "Structural surveyor to report on the subsidence."),
                new SeedRequestPayment(Ago(20), AdjusterA, CostType.Expense, SeedParty.Surveyor, 600m, ExpenseLabel.Surveyor),
                new SeedSendPayment(Ago(19), AdjusterA, PaymentNumber: 1),
            ]),

        // Closed Declined with a Confirmed Expense payment (Expense paid on a declined claim, DOM-82, DOM-83).
        new(
            "IE-PRP-000196",
            "IE",
            LineOfBusiness.Property,
            new SeedClaimant(Id(6, 2, 3), "Ciaran Dunmore", "+353 00 000 1963", "ciaran.dunmore@example.com", "4 Rowan Terrace, Ballyreen, Co. Westlough"),
            "Damp patches and rotten skirting boards in the living room.",
            "4 Rowan Terrace, Ballyreen, Co. Westlough",
            LossDaysAgo: 45,
            ReportedAgo: Ago(44),
            [
                new SeedPickUp(Ago(43, 20), AdjusterB),
                new SeedSetReserve(Ago(43, 18), AdjusterB, CostType.Indemnity, 2_500m, "Initial estimate for replacing the skirting and treating the damp."),
                new SeedSetReserve(Ago(43, 17), AdjusterB, CostType.Expense, 450m, "Surveyor to find the cause of the damp."),
                new SeedRequestPayment(Ago(38), AdjusterB, CostType.Expense, SeedParty.Surveyor, 450m, ExpenseLabel.Surveyor),
                new SeedSendPayment(Ago(37), AdjusterB, PaymentNumber: 1),
                new SeedClose(
                    Ago(30),
                    AdjusterB,
                    ClosureOutcome.Declined,
                    ReasonText: null,
                    DeclineReasonCode: "NotCovered",
                    CustomerExplanation: "The surveyor found that the damp built up slowly over several years, and gradual damage of this kind is not covered by your policy."),
            ]),

        // Further claims: a Requested Indemnity payment older than 48 hours (payment needs action).
        new(
            "UK-MOT-000182",
            "UK",
            LineOfBusiness.Motor,
            new SeedClaimant(Id(6, 1, 12), "Samuel Okonkwo-Hart", "+44 7700 900182", "samuel.okonkwo-hart@example.com", "33 Ferncliffe Road, Westmere, WM3 9AQ"),
            "Rear windscreen shattered by a stone thrown up by a lorry.",
            "A999 dual carriageway near Westmere",
            LossDaysAgo: 15,
            ReportedAgo: Ago(14),
            [
                new SeedPickUp(Ago(13, 20), AdjusterA),
                new SeedSetReserve(Ago(13, 18), AdjusterA, CostType.Indemnity, 2_200m, "Repairer's estimate for the rear windscreen and trim."),
                new SeedApprove(Ago(8), AdjusterA),
                new SeedRequestPayment(Ago(3), AdjusterA, CostType.Indemnity, SeedParty.MotorRepairer, 1_900m, Label: null),
            ]),

        // Further claims: a Failed payment that was not retried (payment needs action).
        new(
            "UK-MOT-000183",
            "UK",
            LineOfBusiness.Motor,
            new SeedClaimant(Id(6, 1, 13), "Lucy Penhallow", "+44 7700 900183", "lucy.penhallow@example.com", "2 Oakapple Yard, Westmere, WM4 1GH"),
            "Bonnet and front grille damaged by a deer on a country lane.",
            "Bramley Lane, near Westmere",
            LossDaysAgo: 20,
            ReportedAgo: Ago(19),
            [
                new SeedPickUp(Ago(18, 20), AdjusterB),
                new SeedSetReserve(Ago(18, 18), AdjusterB, CostType.Indemnity, 1_600m, "Estimate for the bonnet and grille repair."),
                new SeedApprove(Ago(10), AdjusterB),
                new SeedRequestPayment(Ago(5), AdjusterB, CostType.Indemnity, SeedParty.Claimant, 1_400m, Label: null),
                new SeedSimulateBankRejection(Ago(4, 20), AdjusterB, PaymentNumber: 1),
            ]),

        // Further claims: a Cancelled Expense payment.
        new(
            "UK-MOT-000184",
            "UK",
            LineOfBusiness.Motor,
            new SeedClaimant(Id(6, 1, 14), "George Ravensworth", "+44 7700 900184", "george.ravensworth@example.com", "60 Tanners Hill, Westmere, WM5 8KD"),
            "Paintwork keyed along the driver's side overnight.",
            "Tanners Hill, Westmere",
            LossDaysAgo: 10,
            ReportedAgo: Ago(9),
            [
                new SeedPickUp(Ago(8, 20), AdjusterA),
                new SeedSetReserve(Ago(8, 18), AdjusterA, CostType.Indemnity, 1_100m, "Estimate for respraying the driver's side panels."),
                new SeedSetReserve(Ago(8, 17), AdjusterA, CostType.Expense, 300m, "Assessor to inspect the paintwork damage."),
                new SeedRequestPayment(Ago(7), AdjusterA, CostType.Expense, SeedParty.Assessor, 300m, ExpenseLabel.Other),
                new SeedCancelPayment(Ago(6, 20), AdjusterA, PaymentNumber: 1, "The assessor's visit is no longer needed; the repairer's photos are enough."),
            ]),

        // Further claims: taken over from a colleague, with the former assignee in its history.
        new(
            "UK-MOT-000185",
            "UK",
            LineOfBusiness.Motor,
            new SeedClaimant(Id(6, 1, 15), "Isobel Marchbank", "+44 7700 900185", "isobel.marchbank@example.com", "14 Rookery Close, Westmere, WM6 7NB"),
            "Front bumper cracked after rolling into a bollard on an icy slope.",
            "Castle Hill, Westmere",
            LossDaysAgo: 18,
            ReportedAgo: Ago(17),
            [
                new SeedPickUp(Ago(16, 20), AdjusterA),
                new SeedSetReserve(Ago(16, 18), AdjusterA, CostType.Indemnity, 1_300m, "Estimate for a replacement front bumper."),
                new SeedTakeOver(Ago(4), AdjusterB, "Adjuster A is on leave this week, so I am taking over to keep the claim moving."),
            ]),

        // Further claims: close to using up its reserve (FR-129): Indemnity reserve GBP 2,000.00, paid GBP 1,850.00
        // (gross 2,100.00 less the GBP 250.00 property excess), so GBP 150.00 (7.5 %) is still available to pay.
        new(
            "UK-PRP-000186",
            "UK",
            LineOfBusiness.Property,
            new SeedClaimant(Id(6, 1, 16), "Nathan Wrexley", "+44 7700 900186", "nathan.wrexley@example.com", "9 Clover Bank, Westmere, WM9 4LE"),
            "Burst pipe in the loft soaked the landing ceiling and carpet.",
            "9 Clover Bank, Westmere, WM9 4LE",
            LossDaysAgo: 28,
            ReportedAgo: Ago(27),
            [
                new SeedPickUp(Ago(26, 20), AdjusterA),
                new SeedSetReserve(Ago(26, 18), AdjusterA, CostType.Indemnity, 2_000m, "Contractor's estimate for the ceiling and carpet."),
                new SeedApprove(Ago(20), AdjusterA),
                new SeedRequestPayment(Ago(15), AdjusterA, CostType.Indemnity, SeedParty.PropertyContractor, 2_100m, Label: null),
                new SeedSendPayment(Ago(14), AdjusterA, PaymentNumber: 1),
            ]),

        // Further claims: closed Declined (BelowExcess).
        new(
            "UK-MOT-000187",
            "UK",
            LineOfBusiness.Motor,
            new SeedClaimant(Id(6, 1, 17), "Chloe Barrowfield", "+44 7700 900187", "chloe.barrowfield@example.com", "21 Linnet Way, Westmere, WM2 6PZ"),
            "Small dent in the rear bumper from a low-speed bump in a queue.",
            "High Street, Westmere",
            LossDaysAgo: 24,
            ReportedAgo: Ago(23),
            [
                new SeedPickUp(Ago(22, 20), AdjusterA),
                new SeedSetReserve(Ago(22, 18), AdjusterA, CostType.Indemnity, 400m, "Initial estimate before the repairer's quote."),
                new SeedClose(
                    Ago(16),
                    AdjusterA,
                    ClosureOutcome.Declined,
                    ReasonText: null,
                    DeclineReasonCode: "BelowExcess",
                    CustomerExplanation: "The repairer's quote of GBP 320.00 is below your policy excess of GBP 500.00, so there is nothing for us to pay."),
            ]),

        // Further claims: Approved with a coverage-override reason and an active coverage alert (the date of loss is
        // before the UK motor base policy's inception; "Who approved this and why?").
        new(
            "UK-MOT-000188",
            "UK",
            LineOfBusiness.Motor,
            new SeedClaimant(Id(6, 1, 18), "Edward Kingsmere", "+44 7700 900188", "edward.kingsmere@example.com", "4 Pelham Crescent, Westmere, WM1 2XY"),
            "Side window smashed and the radio stolen while parked overnight.",
            "Pelham Crescent, Westmere",
            LossDaysAgo: BasePolicyInceptionDaysAgo + 10,
            ReportedAgo: Ago(7),
            [
                new SeedPickUp(Ago(6, 20), AdjusterA),
                new SeedSetReserve(Ago(6, 18), AdjusterA, CostType.Indemnity, 750m, "Estimate for the side window and a replacement radio."),
                new SeedApprove(Ago(2), AdjusterA, OverrideReason: "The broker confirmed the policy start date was keyed late; cover was in force on the date of loss."),
            ]),

        // Further claims: a loss on the policy's expiry date (covered, no alert), on a UK motor scenario policy whose
        // cover ended in the past (code audit T4.01 follow-up (c)).
        new(
            "UK-MOT-000189",
            "UK",
            LineOfBusiness.Motor,
            new SeedClaimant(Id(6, 1, 19), "Fiona Gatesby", "+44 7700 900189", "fiona.gatesby@example.com", "38 Mallard Street, Westmere, WM7 5QS"),
            "Rear light cluster broken by a cyclist on the last day of cover.",
            "Mallard Street, Westmere",
            LossDaysAgo: ExpiredScenarioPolicyDaysAgo,
            ReportedAgo: Ago(38),
            [
                new SeedPickUp(Ago(37), AdjusterB),
                new SeedSetReserve(Ago(36, 22), AdjusterB, CostType.Indemnity, 350m, "Estimate for a replacement rear light cluster."),
                new SeedApprove(Ago(30), AdjusterB),
            ],
            PolicyId: ExpiredUkMotorPolicyId),

        // S2: payments at and above the GBP 5,000.00 threshold. A net GBP 6,000.00 repairer payment (gross 6,500.00 less
        // the GBP 500.00 excess) needs the Claims Manager's approval on its own (trigger PaymentAmount).
        new(
            "UK-MOT-000193",
            "UK",
            LineOfBusiness.Motor,
            new SeedClaimant(Id(6, 1, 20), "Harriet Lowdham", "+44 7700 900193", "harriet.lowdham@example.com", "11 Quarry Lane, Westmere, WM2 3DF"),
            "Offside wing and door crushed when a van reversed into the parked car.",
            "Quarry Lane, Westmere",
            LossDaysAgo: 14,
            ReportedAgo: Ago(13),
            [
                new SeedPickUp(Ago(12, 20), AdjusterA),
                new SeedSetReserve(Ago(12, 18), AdjusterA, CostType.Indemnity, 8_000m, "Repairer's estimate for the wing, door and respray."),
                new SeedApprove(Ago(6), AdjusterA),
                new SeedRequestPayment(Ago(1), AdjusterA, CostType.Indemnity, SeedParty.MotorRepairer, 6_500m, Label: null),
            ]),

        // S2: a payment that is below the threshold on its own but takes the claim's paid and committed total to GBP 5,000.00
        // or more (net 3,000.00 sent, then net 2,800.00 requested; trigger ClaimTotal).
        new(
            "UK-MOT-000194",
            "UK",
            LineOfBusiness.Motor,
            new SeedClaimant(Id(6, 1, 21), "Rupert Ashdown", "+44 7700 900194", "rupert.ashdown@example.com", "27 Beacon Row, Westmere, WM6 4HJ"),
            "Roof and tailgate damaged by a fallen tree in a storm.",
            "Beacon Row, Westmere",
            LossDaysAgo: 20,
            ReportedAgo: Ago(19),
            [
                new SeedPickUp(Ago(18, 20), AdjusterB),
                new SeedSetReserve(Ago(18, 18), AdjusterB, CostType.Indemnity, 7_000m, "Repairer's estimate for the roof, tailgate and glass."),
                new SeedApprove(Ago(10), AdjusterB),
                new SeedRequestPayment(Ago(9), AdjusterB, CostType.Indemnity, SeedParty.MotorRepairer, 3_500m, Label: null),
                new SeedSendPayment(Ago(8), AdjusterB, PaymentNumber: 1),
                new SeedRequestPayment(Ago(1), AdjusterB, CostType.Indemnity, SeedParty.MotorRepairer, 2_800m, Label: null),
            ]),
    ];

    /// <summary>
    /// The scenario policies the T4.02 rows need beyond the base policies ("Reference seed of T3.04"; code audit T4.01
    /// follow-up (c)): fixed ids of kind 3 with items after 2, each with its own fictional policyholder, added through
    /// the same path as the base policies.
    /// </summary>
    public static IReadOnlyList<SeedScenarioPolicy> ScenarioPolicies { get; } =
    [
        // A UK motor policy whose cover ended in the past, for the "loss on the expiry date" row (UK-MOT-000189).
        new(
            "UK",
            LineOfBusiness.Motor,
            new SeedPolicy(ExpiredUkMotorPolicyId, "UK-POL-MOT-000002", Id(2, 1, 3), "Fiona Gatesby", Excess: 500m, SumInsured: null, Registration: "WM17 RZD", Make: "Norvelle", Model: "Cite 1.0", Address: null, ExpiredDaysAgo: ExpiredScenarioPolicyDaysAgo)),
    ];

    /// <summary>How long before the seed's now a seeded instant lies.</summary>
    private static TimeSpan Ago(int days, int hours = 0) => new(days, hours, 0, 0);

    /// <summary>
    /// A fixed id: <c>5eed000{kind}-0000-4000-8000-0000000{market}{item}</c>. Kinds: 1 users, 2 policyholders,
    /// 3 policies, 4 repairers, 5 vendors, 6 claimants. Scenario policies and their policyholders take items after 2.
    /// </summary>
    private static Guid Id(int kind, int market, int item) =>
        new($"5eed000{kind}-0000-4000-8000-0000000{market:D3}{item:D2}");
}

/// <summary>A seeded staff user; the password comes from <c>Demo:Password</c>.</summary>
/// <param name="Id">Fixed id.</param>
/// <param name="Username">Sign-in name.</param>
/// <param name="DisplayName">Fictional display name.</param>
/// <param name="Role">Role.</param>
internal sealed record SeedUser(Guid Id, string Username, string DisplayName, Role Role);

/// <summary>A seeded repairer (its type follows from its slot in <see cref="SeedMarket"/>).</summary>
/// <param name="Id">Fixed id.</param>
/// <param name="Name">Fictional name.</param>
internal sealed record SeedRepairer(Guid Id, string Name);

/// <summary>A seeded vendor.</summary>
/// <param name="Id">Fixed id.</param>
/// <param name="Name">Fictional name.</param>
/// <param name="Type">Vendor type.</param>
internal sealed record SeedVendor(Guid Id, string Name, VendorType Type);

/// <summary>
/// A seeded base policy and its policyholder. A motor policy has a vehicle and no sum insured; a property policy has an
/// address and a sum insured. Amounts are whole units of the market's configured currency.
/// </summary>
/// <param name="Id">Fixed policy id.</param>
/// <param name="PolicyNumber">Fictional policy number, <c>{market}-POL-{MOT|PRP}-{6 digits}</c>.</param>
/// <param name="PolicyholderId">Fixed policyholder id.</param>
/// <param name="PolicyholderName">Fictional policyholder name.</param>
/// <param name="Excess">Policy excess.</param>
/// <param name="SumInsured">Sum insured of a property policy; null for a motor policy.</param>
/// <param name="Registration">Fictional vehicle registration (motor only).</param>
/// <param name="Make">Fictional vehicle make (motor only).</param>
/// <param name="Model">Fictional vehicle model (motor only).</param>
/// <param name="Address">Fictional property address (property only).</param>
/// <param name="ExpiredDaysAgo">For a scenario policy whose cover ended in the past: days between its expiry date and the
/// business today (inception one year earlier); null for the base cover (inception today − 180 days, one year).</param>
internal sealed record SeedPolicy(
    Guid Id,
    string PolicyNumber,
    Guid PolicyholderId,
    string PolicyholderName,
    decimal Excess,
    decimal? SumInsured,
    string? Registration,
    string? Make,
    string? Model,
    string? Address,
    int? ExpiredDaysAgo = null);

/// <summary>A scenario policy a seeded claim needs beyond its market's base policies ("Reference seed of T3.04").</summary>
/// <param name="Market">Market code (must be one of the seeded markets).</param>
/// <param name="Line">Line of business.</param>
/// <param name="Policy">The policy and its policyholder.</param>
internal sealed record SeedScenarioPolicy(string Market, LineOfBusiness Line, SeedPolicy Policy);

/// <summary>The reference data of one configured market.</summary>
/// <param name="Code">Market code (must be configured in <c>BusinessDefaults:Markets</c>).</param>
/// <param name="MotorRepairer">The market's motor repairer.</param>
/// <param name="PropertyContractor">The market's property contractor.</param>
/// <param name="Vendors">One vendor of each type.</param>
/// <param name="MotorPolicy">The motor base policy.</param>
/// <param name="PropertyPolicy">The property base policy.</param>
internal sealed record SeedMarket(
    string Code,
    SeedRepairer MotorRepairer,
    SeedRepairer PropertyContractor,
    IReadOnlyList<SeedVendor> Vendors,
    SeedPolicy MotorPolicy,
    SeedPolicy PropertyPolicy);

/// <summary>
/// A seeded claim: lodged through <c>Claim.Lodge</c> under its market's base policy of <paramref name="Line"/> (or the
/// scenario policy <paramref name="PolicyId"/>), then taken to its state by <paramref name="Steps"/>, in order.
/// </summary>
/// <param name="Number">Claim number.</param>
/// <param name="Market">Market code (selects the market's base policy, repairers and vendors).</param>
/// <param name="Line">Line of business (selects the motor or property base policy).</param>
/// <param name="Claimant">The fictional claimant.</param>
/// <param name="LossDescription">What happened.</param>
/// <param name="LossLocation">Where it happened.</param>
/// <param name="LossDaysAgo">Days between the date of loss and the market's business today at seed time.</param>
/// <param name="ReportedAgo">How long before the seed's now the claim was reported.</param>
/// <param name="Steps">The aggregate commands and appends, each later than the one before.</param>
/// <param name="PolicyId">The id of a scenario policy of the same market and line (<see cref="SeedScenarioCatalogue.ScenarioPolicies"/>);
/// null for the market's base policy of the line.</param>
internal sealed record SeedClaim(
    string Number,
    string Market,
    LineOfBusiness Line,
    SeedClaimant Claimant,
    string LossDescription,
    string LossLocation,
    int LossDaysAgo,
    TimeSpan ReportedAgo,
    IReadOnlyList<SeedStep> Steps,
    Guid? PolicyId = null);

/// <summary>A fictional claimant.</summary>
/// <param name="Id">Fixed id.</param>
/// <param name="Name">Name.</param>
/// <param name="Phone">Phone number (a range reserved for fiction where the market has one).</param>
/// <param name="Email">E-mail address on a reserved example domain.</param>
/// <param name="Address">Postal address.</param>
internal sealed record SeedClaimant(Guid Id, string Name, string Phone, string Email, string Address);

/// <summary>A party of the claim's market that a seeded payment or message names.</summary>
internal enum SeedParty
{
    /// <summary>The claim's claimant.</summary>
    Claimant,

    /// <summary>The market's motor repairer.</summary>
    MotorRepairer,

    /// <summary>The market's property contractor.</summary>
    PropertyContractor,

    /// <summary>The market's surveyor vendor.</summary>
    Surveyor,

    /// <summary>The market's assessor vendor.</summary>
    Assessor,

    /// <summary>The market's legal vendor.</summary>
    Legal,
}

/// <summary>One step of a seeded claim, run with a back-dated <c>CommandContext</c>.</summary>
/// <param name="Ago">How long before the seed's now the step happens.</param>
/// <param name="By">The staff member who acts.</param>
internal abstract record SeedStep(TimeSpan Ago, SeedUser By);

/// <summary><c>Claim.PickUp</c>.</summary>
/// <param name="Ago">How long before the seed's now.</param>
/// <param name="By">The adjuster.</param>
internal sealed record SeedPickUp(TimeSpan Ago, SeedUser By) : SeedStep(Ago, By);

/// <summary><c>Claim.SetReserve</c> to a new total.</summary>
/// <param name="Ago">How long before the seed's now.</param>
/// <param name="By">The adjuster.</param>
/// <param name="CostType">The cost type.</param>
/// <param name="Total">The new reserve total in the claim's currency.</param>
/// <param name="Reason">The reason recorded.</param>
internal sealed record SeedSetReserve(TimeSpan Ago, SeedUser By, CostType CostType, decimal Total, string Reason) : SeedStep(Ago, By);

/// <summary><c>Claim.AskForInformation</c>.</summary>
/// <param name="Ago">How long before the seed's now.</param>
/// <param name="By">The adjuster.</param>
/// <param name="Reason">The reason recorded.</param>
/// <param name="FollowUpDaysFromToday">The follow-up date in days from the market's business today at seed time.</param>
internal sealed record SeedAskForInformation(TimeSpan Ago, SeedUser By, string Reason, int FollowUpDaysFromToday) : SeedStep(Ago, By);

/// <summary><c>Claim.Approve</c>, with a coverage override reason when the claim's coverage alert is active.</summary>
/// <param name="Ago">How long before the seed's now.</param>
/// <param name="By">The adjuster.</param>
/// <param name="OverrideReason">The coverage override reason (only for a claim whose date of loss is outside its
/// policy's cover); null for none.</param>
internal sealed record SeedApprove(TimeSpan Ago, SeedUser By, string? OverrideReason = null) : SeedStep(Ago, By);

/// <summary><c>Claim.RequestPayment</c>.</summary>
/// <param name="Ago">How long before the seed's now.</param>
/// <param name="By">The adjuster.</param>
/// <param name="CostType">The cost type.</param>
/// <param name="Payee">The payee.</param>
/// <param name="Gross">The gross amount in the claim's currency.</param>
/// <param name="Label">The Expense label (Expense only).</param>
internal sealed record SeedRequestPayment(TimeSpan Ago, SeedUser By, CostType CostType, SeedParty Payee, decimal Gross, ExpenseLabel? Label)
    : SeedStep(Ago, By);

/// <summary><c>Claim.SendPayment</c>, with the reference from <c>IPaymentReferenceGenerator</c>.</summary>
/// <param name="Ago">How long before the seed's now.</param>
/// <param name="By">The adjuster.</param>
/// <param name="PaymentNumber">The per-claim payment number.</param>
internal sealed record SeedSendPayment(TimeSpan Ago, SeedUser By, int PaymentNumber) : SeedStep(Ago, By);

/// <summary><c>Claim.Close</c> with an outcome and its details (code audit T4.01 follow-ups (a) and (b)).</summary>
/// <param name="Ago">How long before the seed's now.</param>
/// <param name="By">The adjuster.</param>
/// <param name="Outcome">The outcome.</param>
/// <param name="ReasonText">The closure text (Withdrawn and Duplicate).</param>
/// <param name="DeclineReasonCode">The configured decline reason code (Declined); only the code is stored.</param>
/// <param name="CustomerExplanation">The explanation for the customer (Declined).</param>
/// <param name="OriginalNumber">The number of the original claim (Duplicate), seeded earlier in catalogue order.</param>
internal sealed record SeedClose(
    TimeSpan Ago,
    SeedUser By,
    ClosureOutcome Outcome,
    string? ReasonText,
    string? DeclineReasonCode = null,
    string? CustomerExplanation = null,
    string? OriginalNumber = null)
    : SeedStep(Ago, By);

/// <summary><c>Claim.Reopen</c>.</summary>
/// <param name="Ago">How long before the seed's now.</param>
/// <param name="By">The adjuster, who becomes the assignee.</param>
/// <param name="Reason">The reason recorded.</param>
internal sealed record SeedReopen(TimeSpan Ago, SeedUser By, string Reason) : SeedStep(Ago, By);

/// <summary><c>Claim.TakeOver</c>.</summary>
/// <param name="Ago">How long before the seed's now.</param>
/// <param name="By">The adjuster taking over, who becomes the assignee.</param>
/// <param name="Reason">The reason recorded.</param>
internal sealed record SeedTakeOver(TimeSpan Ago, SeedUser By, string Reason) : SeedStep(Ago, By);

/// <summary><c>Claim.CancelPayment</c>.</summary>
/// <param name="Ago">How long before the seed's now.</param>
/// <param name="By">The adjuster.</param>
/// <param name="PaymentNumber">The per-claim payment number.</param>
/// <param name="Reason">The reason recorded.</param>
internal sealed record SeedCancelPayment(TimeSpan Ago, SeedUser By, int PaymentNumber, string Reason) : SeedStep(Ago, By);

/// <summary><c>Claim.SimulateBankRejection</c>: the payment becomes <c>Failed</c>.</summary>
/// <param name="Ago">How long before the seed's now.</param>
/// <param name="By">The adjuster.</param>
/// <param name="PaymentNumber">The per-claim payment number.</param>
internal sealed record SeedSimulateBankRejection(TimeSpan Ago, SeedUser By, int PaymentNumber) : SeedStep(Ago, By);

/// <summary>A repairer message: <c>Message.CreateOutbound</c> or <c>Message.LogInbound</c>.</summary>
/// <param name="Ago">How long before the seed's now.</param>
/// <param name="By">The adjuster who records it.</param>
/// <param name="Direction">Outbound or inbound.</param>
/// <param name="Repairer">The repairer of the thread.</param>
/// <param name="Text">The message text.</param>
internal sealed record SeedRepairerMessage(TimeSpan Ago, SeedUser By, MessageDirection Direction, SeedParty Repairer, string Text)
    : SeedStep(Ago, By);
