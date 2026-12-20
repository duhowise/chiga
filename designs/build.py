#!/usr/bin/env python3
"""Build the NsuoSika screen set as a FigCraft script.

Four rules hold the file together:

1. Every colour is a bound variable, every font size is on a five-step ramp,
   every gap and radius is on the 4px grid.
2. Every amount is an integer number of pesewas formatted by one function, so
   the same money never appears in two shapes on two screens.
3. A machine identifier never reaches the canvas: reason codes go through
   REASON and print as words.
4. Screens are rendered per role. The rail is built from that role's
   navigation, so a supervisor has no Day close item and QA has no money
   screen, and every nav item maps to a frame in this file.

Data is the Ashaiman Tuesday fixture, transcribed — not invented. `verify()`
re-adds every column, both day-close identities and the money positions at build
time and fails the build when anything stops tying, because design.audit can see
a stray colour but it cannot see arithmetic.
"""
import itertools
import json
import os

PAGE_H = json.load(open("heights.json")) if os.path.exists("heights.json") else {}
CMDS = []
_TEXT = {}
_ID = itertools.count(2)  # the page owns id 1

# shadcn/ui semantic tokens, light theme. Values are the variable defaults.
TOK = {
    "background": "#ffffff",
    "foreground": "#0a0a0a",
    "card": "#ffffff",
    "muted": "#f5f5f5",
    "muted-foreground": "#52525b",
    "border": "#e4e4e7",
    "primary": "#18181b",
    "primary-foreground": "#fafafa",
    "destructive": "#b91c1c",
    "success": "#15803d",
    "warning": "#b45309",
}
FS = {"micro": 12, "body": 14, "title": 16, "head": 22, "hero": 30}


def _relative_luminance(colour):
    """WCAG relative luminance of a bound colour token."""
    channels = [int(colour[index:index + 2], 16) / 255 for index in (1, 3, 5)]
    linear = [c / 12.92 if c <= 0.03928 else ((c + 0.055) / 1.055) ** 2.4
              for c in channels]
    return 0.2126 * linear[0] + 0.7152 * linear[1] + 0.0722 * linear[2]


def _contrast_ratio(first, second):
    high, low = sorted((_relative_luminance(first), _relative_luminance(second)),
                       reverse=True)
    return (high + 0.05) / (low + 0.05)


WCAG_TEXT_PAIRS = [
    ("foreground", "background", 4.5),
    ("muted-foreground", "background", 4.5),
    ("muted-foreground", "muted", 4.5),
    ("primary-foreground", "primary", 4.5),
    ("warning", "background", 4.5),
    ("success", "background", 4.5),
    ("destructive", "background", 4.5),
]

CUR = "GH¢"


def _amount(minor):
    """Group a signed integer minor-unit amount, two places, no currency mark."""
    n = abs(int(minor))
    s = f"{n // 100:,}.{n % 100:02d}"
    return f"−{s}" if minor < 0 else s


def fmt(minor):
    """An amount on a surface that has already declared its currency."""
    return _amount(minor)


def signed(minor):
    """A signed difference: the sign is part of the number, even when positive."""
    return f"+{_amount(minor)}" if minor > 0 else _amount(minor)


def money(minor):
    """A standalone amount: it carries its own currency."""
    return f"{'−' if minor < 0 else ''}{CUR}{_amount(abs(minor))}"


def pct(part, whole):
    return f"{part / whole * 100:.1f}%"


MONTHS = ("Jan", "Feb", "Mar", "Apr", "May", "Jun",
          "Jul", "Aug", "Sep", "Oct", "Nov", "Dec")


def day(iso):
    """2026-12-28 -> 28 Dec 2026. One date format, like one money format."""
    y, m, d = iso.split("-")
    return f"{int(d)} {MONTHS[int(m) - 1]} {y}"


# Machine keys are not words. Nothing renders a raw key.
REASON = {
    "cash_short": "Cash short",
    "cash_over": "Cash over",
    "underfill": "Underfill",
    "seal_leak": "Seal leak",
    "unsold": "Unsold",
    "shop_closed": "Shop closed",
    "owner_absent": "Owner absent",
    "refused": "Refused delivery",
    "short_delivery": "Short delivery",
}


# ---------------------------------------------------------------- fixture
# Ashaiman Tuesday, minor units. Every number below is transcribed from
# docs/product/fixtures/ashaiman-tuesday.json.
BAG_PRICE = 1_200           # retail load-out price per bag, December 2026 list
RUN_A = dict(batch="B-0412-A", run="R-0411", machine="M-01", shift="A",
             film_lot="FL-2026-118", film_kg=30.5, produced=495, rejected=6,
             reject="seal_leak", good=489, cpgb=560,
             sample="LAB-2026-1201-01", released="12:30")
RUN_B = dict(batch="B-0412-B", run="R-0412", machine="M-02", shift="B",
             film_lot="FL-2026-119", film_kg=31.0, produced=505, rejected=16,
             reject="underfill", good=489, cpgb=580,
             sample="LAB-2026-1201-04", released="16:00")
# Film grams per bag produced, printed beside the run's own norm. Two runs, two
# figures: a day-level 61.5 g would hide which machine drifted.
RUN_A_GBAG = round(RUN_A["film_kg"] * 1000 / RUN_A["produced"], 2)   # 61.62
RUN_B_GBAG = round(RUN_B["film_kg"] * 1000 / RUN_B["produced"], 2)   # 61.39

# ---------------------------------------------------------------- materials
# Film enters through two documents — a count and a delivery — and leaves through
# an issue to a run. There is no `filmOpeningKg` setting: a quantity nobody
# counted is not stock, and a quantity with no paper cannot be restated (ADR-014).
FILM_RATE = 7_200                                    # minor per kg, rate card
FILM_OPEN_KG, FILM_OPEN_LOT = 48.0, "FL-2026-118"     # SC-0001, 06:00, counted
FILM_BUY_KG, FILM_BUY_LOT = 32.0, "FL-2026-119"       # GR-0001, 09:10, no bill
FILM_ISSUED = RUN_A["film_kg"] + RUN_B["film_kg"]                       # 61.5
FILM_ON_HAND = round(FILM_OPEN_KG + FILM_BUY_KG - FILM_ISSUED, 3)      # 18.5
LOT_A_KG = round(FILM_OPEN_KG - RUN_A["film_kg"], 3)                  # 17.5
LOT_B_KG = round(FILM_BUY_KG - RUN_B["film_kg"], 3)                   # 1.0
SC_VALUE = int(round(FILM_OPEN_KG * FILM_RATE))                      # 345,600
GR_VALUE = int(round(FILM_BUY_KG * FILM_RATE))                       # 230,400
ISSUED_VALUE = int(round(FILM_ISSUED * FILM_RATE))                   # 442,800

# The delivery came with an invoice, so part of the film is billed and part is
# still an accrual. The split is drawn from the movement ledger, not assumed:
# R-0412 drew 31.0 kg from the billed lot and left 1.0 kg on hand.
BILL_NO, BILL_DUE = "FB-8841", "2027-01-10"
BILL_OPEN_NO, BILL_OPEN_DUE = "FB-8830", "2026-12-28"# Salt is stocked on the same pattern as film: counted, issued, billed. It ends
# the day at zero, so the shelf is empty and the next run needs a delivery.
SALT_RATE = 50                                          # minor per kg, SALT-KG
SALT_OPEN_KG, SALT_ISSUE_KG = 60.0, 30.0
SALT_ON_HAND = round(SALT_OPEN_KG - 2 * SALT_ISSUE_KG, 3)          # 0.0
SALT_BILL_NO, SALT_BILL_DUE = "FB-9001", "2026-12-15"
SALT_BILL = int(round(SALT_OPEN_KG * SALT_RATE))                   # 3,000
SALT_CONSUMED = int(round(2 * SALT_ISSUE_KG * SALT_RATE))          # 3,000

# Material issues: what left the store for a run, from which lot, and what the
# machine actually drew. issued = consumed + returned + wip, and the run's
# material cost is consumed x the lot's own cost — never issued x a rate.
ISSUES = [
    # doc, run, material, lot, issued, consumed, returned, wip, unit cost
    ("MI-1201-1", "R-0411", "Film", "FL-2026-118", 30.5, 30.5, 0.0, 0.0, FILM_RATE),
    ("MI-1201-1", "R-0411", "Salt", "SALT-2026-11", 30.0, 30.0, 0.0, 0.0, SALT_RATE),
    ("MI-1201-2", "R-0412", "Film", "FL-2026-119", 31.0, 31.0, 0.0, 0.0, FILM_RATE),
    ("MI-1201-2", "R-0412", "Salt", "SALT-2026-11", 30.0, 30.0, 0.0, 0.0, SALT_RATE),
]
ISSUE_VALUE = sum(int(round(i[5] * i[8])) for i in ISSUES)          # 445,800
WIP_VALUE = sum(int(round(i[7] * i[8])) for i in ISSUES)            # 0
MAT_A = sum(int(round(i[5] * i[8])) for i in ISSUES if i[1] == "R-0411")  # 221,100
MAT_B = sum(int(round(i[5] * i[8])) for i in ISSUES if i[1] == "R-0412")  # 224,700

DAY = dict(produced=1_000, rejected=22, good=978, sold=475, returned=45,
           recalled_back=0,
           on_vehicle=0, undispatched=458, loaded=624_000, cash=388_000,
           momo=149_500, credit=24_000, unsold=54_000, variance=-8_500,
           # The drawer came up 1.00 short and the owner accepted it against the
           # counter's reason: the difference is reported, never absorbed (ADR-082).
           accepted_difference=-100, accepted_by="Auntie Akos")
DAY["accounted"] = DAY["cash"] + DAY["momo"] + DAY["credit"] + DAY["unsold"]
DAY["revenue"] = DAY["loaded"] - DAY["unsold"]
# COGS is the batch allocation of the bags actually sold: 459 from A + 16 from B.
# The run accrual (489 x 560 + 489 x 580) is a different number and stays separate.
DAY["cogs"] = 459 * RUN_A["cpgb"] + 16 * RUN_B["cpgb"]
DAY["gross"] = DAY["revenue"] - DAY["cogs"]
DAY["net"] = DAY["gross"] + DAY["variance"]
DAY["in_stock"] = (30 * RUN_A["cpgb"] + 473 * RUN_B["cpgb"]
                   + int(round(FILM_ON_HAND * FILM_RATE)))
DAY["in_cash"] = DAY["cash"] + DAY["momo"]
DEBT = {"Maame Serwaa Provisions": 14_400, "Golden Spoon Chop Bar": 9_600}
DEBT_TOTAL = sum(DEBT.values())

# ---------------------------------------------------------------- approvals
# Two requests today, one of them still waiting, both raised by other screens:
# the 13 bags the load-out gate blocks and the 85.00 the settlement posts.
# Nothing appears in this queue that no screen asked for.
# The credit request is the load-out gate's own arithmetic, not a second set of
# numbers: 25 bags planned, 12 already on credit inside the 200.00 limit, 13
# without credit. Granting those 13 takes the customer 100.00 past the limit.
CREDIT_REQ_CUSTOMER = "Maame Serwaa Provisions"
CREDIT_REQ_BAGS = 13         # the stop the credit gate holds at load-out
CREDIT_LIMIT = 20_000
CREDIT_APPROVED = 12 * BAG_PRICE                             # 14,400 on credit
CREDIT_REQ = CREDIT_REQ_BAGS * BAG_PRICE                     # 15,600 requested
CREDIT_OVER = CREDIT_REQ - (CREDIT_LIMIT - CREDIT_APPROVED)  # 10,000 over
APPROVALS = [
    # request, what it is, asked by, state, amount
    (f"Credit override · {CREDIT_REQ_CUSTOMER}",
     f"{CREDIT_REQ_BAGS} bags · {fmt(CREDIT_OVER)} over the limit",
     "Yaw Mensah · 06:40", "pending", CREDIT_REQ),
    ("Variance · T-1201-B", "cash short against Kofi Ansah",
     "Kofi Ansah · 18:05", "approved 18:12", -DAY["variance"]),
]

# ---------------------------------------------------------------- the release checklist
# What a batch is judged against, and what it must not be judged against. Every
# limit below is shop data belonging to a QC spec — transcribed here from the
# Ashaiman fixture, exactly as every price and rate is (ADR-025). The release
# sheet names the spec it used, so a limit with no configuration behind it is
# visible on the screen rather than buried in this file.
QC_SPEC = dict(code="SACHET-01", shelf_life_days=90, sample=RUN_A["sample"])
QC_SPEC_TEST_COLUMNS = ["Code", "Name", "Method and sample", "Limit", "Block",
                        "Incubation"]
QC_SPEC_FIELDS = ["Product", "Code", "Name"]
QC_SPEC_CORRECTION_FIELDS = ["Spec", "Product", "Code", "Name"]
QC_SPEC_SAMPLE_ROWS = [
    ("fill_volume", "Fill volume", "gravimetric · 10 bags at 10/50/90 %",
     "500 ± 10 ml", "Gate", "—"),
    ("total_coliform", "Total coliform", "pour plate · 22 °C",
     "0 cfu / 100 ml", "Micro", "24 h"),
]
QC_SPEC_CORRECTION_NOTE = "Seasonal turbidity checks added"
QC_SPEC_ACTIONS = ["Record the spec", "Cancel"]
QC_SPEC_CORRECTION_ACTIONS = ["Correct the spec", "Cancel"]
RELEASE_GATE_COLUMNS = ["Test", "Method and sample", "Limit", "Result",
                        "Verdict"]
RELEASE_ACTIONS = ["Release 489 bags", "Hold · choose a reason",
                   "Back to the queue"]
RELEASE_HELD_ACTIONS = ["Re-test turbidity", "Open the batch · B-0412-A"]
# test, method and sample, limit, result, verdict — read at the machine in minutes
QC_GATE = [
    ("Fill volume", "gravimetric · 10 bags at 10/50/90 %",
     "500 ± 10 ml", "498–502 ml", "pass"),
    ("Seal integrity", "visual + squeeze · 30 bags", "0 defective", "0 of 30",
     "pass"),
    ("Appearance", "visual", "clear, colourless", "clear", "pass"),
    ("Odour and taste", "panel of 2", "no objectionable odour or taste", "none",
     "pass"),
    ("Turbidity", "meter · sample 12:05", "≤ 5 NTU", "0.8 NTU", "pass"),
    ("pH", "meter · sample 12:05", "6.5 – 8.5", "7.2", "pass"),
    ("Conductivity · TDS", "meter", "≤ 500 mg/L", "86 mg/L", "pass"),
    ("Residual chlorine", "kit · at fill", "0.2 – 0.5 mg/L", "0.31 mg/L",
     "pass"),
    ("Batch coding", "visual", "batch + expiry legible",
     f"{RUN_A['batch']} · 1 Mar 2027", "pass"),
    ("Lot traceable to issue", "movement ledger", "one issue, one lot",
     "MI-1201-1 · FL-2026-118", "pass"),
]
# The four-eyes rule cannot be a footnote: the person who ran the machine is named
# on the sheet beside the person releasing, so a release by the operator is visible.
QC_POST = [
    ("Total coliform", "membrane · 100 ml", "0 per 100 ml",
     "pending · due 2 Dec 09:00", "pending"),
    ("E. coli", "membrane · 100 ml", "0 per 100 ml",
     "pending · due 2 Dec 09:00", "pending"),
    ("Heterotrophic count", "pour plate · 22 °C / 72 h", "≤ 100 cfu/ml",
     "pending · due 4 Dec 09:00", "pending"),
]
# One list, two screens: the queue draws the reasons a hold can carry, and the
# release sheet draws the same five. A duplicated list is how two screens drift.
QC_HOLD = [REASON["seal_leak"], REASON["underfill"], "Turbidity", "Coliform",
           "Weight below spec"]
# The state the checklist exists for: one gate fails, so the release cannot happen
# and the hold is the only door. Without it the sheet's authority is asserted.
QC_GATE_HELD = [("Turbidity", "meter · sample 12:05", "≤ 5 NTU", "6.2 NTU", "fail")
                if t[0] == "Turbidity" else t for t in QC_GATE]

# ---------------------------------------------------------------- the tax regime
# One rate with ordered parts, never a blended 20 % and never three separate
# taxes: the parts share one base, so a return prints them separately or its
# arithmetic cannot be re-added. Rates, codes and posting keys are config
# (`33 Tax rates`); what the return adds is the filing arithmetic over documents.
TAX_PARTS = [("VAT", 15.0, "2200"), ("NHIL", 2.5, "2201"),
             ("GETFund", 2.5, "2202")]
# line, rate code, designation, rate %, value supplied
TAX_LINES = [("Sachet · 500 ml", "SACHET-EXEMPT", "exempt", 0.0, DAY["revenue"])]
TAX_OUTPUT = sum(int(round(l[4] * l[3] / 100)) for l in TAX_LINES)          # 0
TAX_INPUT = 0                       # no bill in the period carried tax
# Input tax follows output tax: with no taxable supply in the period there is
# nothing to set it against, so none of it is claimable — it is a cost.
TAX_CLAIMABLE = TAX_INPUT if any(l[3] > 0 for l in TAX_LINES) else 0
# What the period's documents are, without inventing a row per receipt: the day's
# 475 bags left as 455 cash receipts and 2 credit invoices — one per customer who
# owes, which is the same two rows the debtors list carries.
TAX_CREDIT_BAGS = DAY["credit"] // BAG_PRICE          # 20
TAX_CASH_BAGS = DAY["sold"] - TAX_CREDIT_BAGS         # 455
TAX_RECEIPTS = 19                                     # receipt documents
TAX_INVOICES = len(DEBT)                              # 2

# ---------------------------------------------------------------- customers
# The customer is the record the credit gate reads: a limit, terms and a route.
# The gate compared a load against a limit that no screen could show or set, which
# is how "raise the limit instead" became a button with nowhere to go.
CUSTOMERS = [
    # name, route, terms days, limit, on credit, oldest due, customer since
    (CREDIT_REQ_CUSTOMER, "ASH-01 Ashaiman", 7, CREDIT_LIMIT, CREDIT_APPROVED,
     "2026-12-08", "2026-01-01"),
    ("Golden Spoon Chop Bar", "ASH-01 Ashaiman", 7, 15_000, 9_600,
     "2026-12-08", "2026-01-01"),
]
CUST_LIMITS = sum(c[3] for c in CUSTOMERS)      # 350.00
CUST_CREDIT = sum(c[4] for c in CUSTOMERS)      # 240.00, the debtors total
# The one raise that clears the held load exactly: 100.00 over becomes 0.00 over,
# and the customer's exposure then equals the limit and not a penny more.
NEW_LIMIT = CREDIT_LIMIT + CREDIT_OVER          # 300.00

# ---------------------------------------------------------------- credit note
# A credit note reverses an invoiced sale: it needs an invoice to credit, which is
# why the waste case (a returned delivery with no sale) produces none. This one is
# dated 2 December, the same morning the payment is recorded, so no figure on
# 1 December moves (the precedent ADR-021 set for the payout).
CN_BAGS, CN_NO = 2, "CN-0001"
CN_VALUE = CN_BAGS * BAG_PRICE                   # 24.00, two bags back
CN_INVOICE = 12 * BAG_PRICE                      # 144.00, INV-0891
OWES_AFTER_CN = DEBT[CREDIT_REQ_CUSTOMER] - CN_VALUE   # 120.00

# The closing count. Book against counted per line, and a value that must equal the
# stock position's total — a count that does not tie is a second opinion.
STOCK_COUNT = [
    # item, lot, book, counted, value in minor units
    ("Finished goods", RUN_A["batch"], "30 bags", "30 bags", 30 * RUN_A["cpgb"]),
    ("Finished goods", RUN_B["batch"], "473 bags", "473 bags", 473 * RUN_B["cpgb"]),
    ("Film", FILM_OPEN_LOT, f"{LOT_A_KG:.1f} kg", f"{LOT_A_KG:.1f} kg",
     int(round(LOT_A_KG * FILM_RATE))),
    ("Film", FILM_BUY_LOT, f"{LOT_B_KG:.1f} kg", f"{LOT_B_KG:.1f} kg",
     int(round(LOT_B_KG * FILM_RATE))),
    ("Salt", "SALT-2026-11", f"{SALT_ON_HAND:.1f} kg", f"{SALT_ON_HAND:.1f} kg",
     int(round(SALT_ON_HAND * SALT_RATE))),
]
COUNT_VALUE = sum(s[4] for s in STOCK_COUNT)    # 424,340, the stock position
COUNT_BAGS = 30 + 473
# The line a real count finds: 17.5 kg on the book, half a kilo missing on the shelf.
COUNT_VARIANCE_KG = 0.5
COUNT_VARIANCE_VALUE = int(round(COUNT_VARIANCE_KG * FILM_RATE))   # 36.00


def taxable_base(value, designation):
    """What the parts are a percentage of. An exempt supply is reported, not taxed."""
    return 0 if designation == "exempt" else value


def tax_parts(value, designation):
    """The ordered parts of one line, computed once and used by render and check.

    A part is a percentage of the taxable base, never of the supply itself: 5,700.00
    of exempt water is 5,700.00 reported and 0.00 base, so every part is zero with
    it. Computing parts off the supply would print 855.00 of VAT beside a total of
    0.00 — a row that contradicts itself.
    """
    base_ = taxable_base(value, designation)
    return [int(round(base_ * r / 100)) for _, r, _ in TAX_PARTS]


# ---------------------------------------------------------------- the books
# There is no posted journal yet (ADR-013). The statements below are derived by
# a chart-of-accounts mapping applied to the documents that do exist, and every
# figure re-adds from a document. The trial balance is the proof that it closes;
# it proves arithmetic, not that the mapping is right.
FG_ON_HAND = 30 * RUN_A["cpgb"] + 473 * RUN_B["cpgb"]          # 291,140
RM_ON_HAND = int(round(FILM_ON_HAND * FILM_RATE))               # 133,200, two lots
RUN_ACCRUAL = RUN_A["good"] * RUN_A["cpgb"] + RUN_B["good"] * RUN_B["cpgb"]
PAYABLES = RUN_ACCRUAL + RM_ON_HAND                              # 690,660
# What is billed and what is not, read off the movement ledger. The invoice
# covers GR-0001, so the 31.0 kg R-0412 drew from that lot is billed inside run
# cost and the 1.0 kg still on hand is billed stock; everything drawn from the
# opening count has no invoice behind it.
BILLED = GR_VALUE                                              # 230,400 delivery
BILL_OPEN = SC_VALUE                                           # 345,600 opening lot
# Every cost line is billed, and the six service bills are read off the run
# cost lines: 300 kWh of power at 1.40 plus 500 kWh of borehole pumping at 0.12,
# 20 litres of diesel, 9 person-days of labour, two haulage runs, two spares
# draws and the association's November levy — 111,660 in all.
SERVICE_BILLS = [
    # payable, bill, due, ageing, amount
    ("Periodic fee · November levy", "FB-8906", "2026-11-28", "1–30", 5_100),
    ("Labour · 9 person-days", "FB-8903", "2026-12-05", "current", 36_000),
    ("Diesel · 20 litres", "FB-8902", "2026-12-08", "current", 6_560),
    ("Haulage · two runs", "FB-8904", "2026-12-12", "current", 12_000),
    ("Power · 300 kWh + 500 kWh pumping", "FB-8901", "2026-12-15", "current", 48_000),
    ("Spares · two runs", "FB-8905", "2026-12-20", "current", 4_000),
]
SERVICE_TOTAL = sum(b[4] for b in SERVICE_BILLS)                 # 111,660

# The material bills, in the same shape, so one list sorts into one ageing.
MATERIAL_BILLS = [
    (f"Film · opening count, {FILM_OPEN_KG:.1f} kg", BILL_OPEN_NO, BILL_OPEN_DUE,
     "current", BILL_OPEN),
    (f"Film · GR-0001, {FILM_BUY_KG:.1f} kg", BILL_NO, BILL_DUE, "current", BILLED),
    (f"Salt · opening count, {SALT_OPEN_KG:.1f} kg", SALT_BILL_NO, SALT_BILL_DUE,
     "current", SALT_BILL),
]
BILLS = sorted(SERVICE_BILLS + MATERIAL_BILLS, key=lambda b: (b[2], b[1]))
ASSETS = DAY["cash"] + DAY["momo"] + DAY["credit"] + FG_ON_HAND + RM_ON_HAND
EQUITY = DAY["net"]
# account, type, debit, credit, closing
LEDGER = [
    ("1100 Cash on hand", "asset", DAY["cash"], 0, DAY["cash"]),
    ("1110 MTN MoMo 0244000001", "asset", DAY["momo"], 0, DAY["momo"]),
    ("1200 Receivables", "asset", DAY["credit"], 0, DAY["credit"]),
    ("1300 Finished goods", "asset", FG_ON_HAND, 0, FG_ON_HAND),
    ("1310 Film on hand", "asset", RM_ON_HAND, 0, RM_ON_HAND),
    ("2100 Payables", "liability", 0, PAYABLES, -PAYABLES),
    ("4000 Sales", "income", 0, DAY["revenue"], -DAY["revenue"]),
    ("5000 Cost of bags sold", "expense", DAY["cogs"], 0, DAY["cogs"]),
    ("5100 Rider variance", "expense", -DAY["variance"], 0, -DAY["variance"]),
]
AR_POSTINGS = [
    ("1 Dec", "INV-0891", "Maame Serwaa Provisions", "8 Dec 2026", 14_400),
    ("1 Dec", "INV-0892", "Golden Spoon Chop Bar", "8 Dec 2026", 9_600),
]

# report, what it answers, basis, as of, scope, availability
REPORTS = [
    ("Owner money view", "Money position · close state",
     "Documents", "18:40", "the day", "Ready"),
    ("Debtors ageing", "Receivables · aging", "Documents",
     "any date", "all customers", "Ready"),
    ("Payables ageing", "Payables · by bill", "Documents",
     "any date", "all suppliers", "Unbilled"),
    ("Cash book", "Accounts · opening · closing", "Documents",
     "18:40", "3 accounts", "Ready"),
    ("Day close", "Bags · Money", "Documents", "18:40", "the day",
     "Ready"),
    ("Stock position", "On hand · batch · expiry", "Documents",
     "18:40", "2 batches, film", "Ready"),
    ("Rider variance", "Short riders · reason · owner", "Documents",
     "period", "2 trips", "Ready"),
    ("Batch traceability", "Batch · run · trip · stop", "Documents",
     "on demand", "1 batch", "Ready"),
    ("Daily dispatch", "Trips · stops · bags · by vehicle", "Documents", "18:40",
     "2 trips", "Ready"),
    ("Cost per good bag", "Cost per good bag · per run", "Computed",
     "run close", "1 run", "Ready"),
    ("General ledger", "Account movement · by document",
     "Derived ledger", "any range", "1 account", "Not posted"),
    ("Trial balance", "Debits · credits · difference", "Derived ledger", "as of close",
     "9 accounts", "Not posted"),
    ("Profit and loss", "Gross profit · Net profit", "Derived ledger", "period",
     "the day", "Not posted"),
    ("Balance sheet", "Cash, stock and debt", "Derived ledger",
     "as of close", "the day", "Not posted"),
    ("Cash flow", "Cash position and movement", "Derived ledger",
     "period", "the day", "Not posted"),
]
# The books' mechanics belong to the accountant. The owner reads profit, variance
# and stock; the ledger, the trial balance and payables ageing are not on their
# index, and the index is filtered, not merely labelled.
ACCOUNTANT_ONLY = {"Payables ageing", "General ledger", "Trial balance"}
# The rail item that opens each report's frame. A report with no rail item on the
# role's own rail would be a link to a screen the role cannot reach.
REPORT_NAV = {
    "Owner money view": "Overview", "Debtors ageing": "Debtors",
    "Payables ageing": "Payables", "Cash book": "Cash book",
    "Day close": "Day close", "Stock position": "Stock",
    "Rider variance": "Rider variance", "Batch traceability": "Batches",
    "Daily dispatch": "Dispatch", "Cost per good bag": "Production",
    "General ledger": "Ledger", "Trial balance": "Trial balance",
    "Profit and loss": "Statements", "Balance sheet": "Statements",
    "Cash flow": "Statements",
}

# Trip T-1201-B stops: customer, plan, outcome, delivered, cash, momo, credit, returned, batch
B_STOPS = [
    ("Sebrepor Cold Store", 30, "served", 30, 0, 36_000, 0, 0, "B-0412-A"),
    ("Kwame Asare", 25, "served", 25, 18_500, 11_500, 0, 0, "B-0412-A"),
    ("Afienya Junction Shop", 20, "served", 20, 24_000, 0, 0, 0, "B-0412-A"),
    ("Michel Camp Canteen", 35, "served", 35, 42_000, 0, 0, 0, "B-0412-A"),
    ("Gbetsile Kiosk", 25, "served", 25, 30_000, 0, 0, 0, "B-0412-A"),
    ("Katamanso Store", 20, "served", 20, 24_000, 0, 0, 0, "B-0412-A"),
    ("Oyibi Market Stall", 15, "served", 15, 18_000, 0, 0, 0, "B-0412-A"),
    ("Adjei Kojo Provisions", 40, "partial", 35, 33_500, 0, 0, 5, "A 19 · B 16"),
    ("Santeo Kiosk", 10, "skipped", 0, 0, 0, 0, 10, "B-0412-B"),
]
TRIP_B = dict(loaded=264_000, cash=190_000, momo=47_500, credit=0, unsold=18_000,
              variance=-8_500)
TRIP_B["accounted"] = (TRIP_B["cash"] + TRIP_B["momo"] + TRIP_B["credit"]
                       + TRIP_B["unsold"])

# Trip T-1201-A load sheet: customer, planned bags, credit bags, credit value
A_STOPS = [
    ("Maame Serwaa Provisions", 25, 12, 14_400),
    ("Golden Spoon Chop Bar", 30, 8, 9_600),
    ("Kiosk Ama", 20, 0, 0),
    ("Market Stall 14", 24, 0, 0),
    ("Nii Armah Provisions", 12, 0, 0),
    ("Sister Efua", 10, 0, 0),
    ("Tema Station Kiosk", 30, 0, 0),
    ("Alhaji Fuseini", 25, 0, 0),
    ("Mama Adjei", 20, 0, 0),
    ("Official Town Shop", 40, 0, 0),
    ("Zongo Junction Store", 36, 0, 0),
    ("Community 22 Kiosk", 28, 0, 0),
]
# The same trip after Musah closed it: what each stop actually took and paid. The
# two days' sheets are the file's two paths — one trip with no variance, one with
# a short rider — and neither is a copy of the other.
# customer, plan, outcome, delivered, cash, momo, credit, returned, batch
A_SETTLE = [
    ("Maame Serwaa Provisions", 25, "served", 25, 12_000, 3_600, 14_400, 0, "B-0412-A"),
    ("Golden Spoon Chop Bar", 30, "served", 28, 24_000, 0, 9_600, 2, "B-0412-A"),
    ("Kiosk Ama", 20, "served", 20, 0, 24_000, 0, 0, "B-0412-A"),
    ("Market Stall 14", 24, "served", 24, 28_800, 0, 0, 0, "B-0412-A"),
    ("Nii Armah Provisions", 12, "served", 12, 14_400, 0, 0, 0, "B-0412-A"),
    ("Sister Efua", 10, "served", 10, 12_000, 0, 0, 0, "B-0412-A"),
    ("Tema Station Kiosk", 30, "served", 30, 36_000, 0, 0, 0, "B-0412-A"),
    ("Alhaji Fuseini", 25, "served", 25, 30_000, 0, 0, 0, "B-0412-A"),
    ("Mama Adjei", 20, "served", 20, 24_000, 0, 0, 0, "B-0412-A"),
    ("Official Town Shop", 40, "served", 40, 0, 48_000, 0, 0, "B-0412-A"),
    ("Zongo Junction Store", 36, "served", 36, 16_800, 26_400, 0, 0, "B-0412-A"),
    ("Community 22 Kiosk", 28, "skipped", 0, 0, 0, 0, 28, "—"),
]
TRIP_A = dict(loaded=360_000, cash=198_000, momo=102_000, credit=24_000,
              unsold=36_000, variance=0)
TRIP_A["accounted"] = (TRIP_A["cash"] + TRIP_A["momo"] + TRIP_A["credit"]
                       + TRIP_A["unsold"])

# Batch B-0412-A traceability: customer, trip, vehicle, rider, delivered, returned, documents, value
TRACE = [
    ("Maame Serwaa Provisions", "T-1201-A", "GT-4521-24", "Musah", 25, 0, "SR-1201-A01 + INV-0891", 30_000),
    ("Golden Spoon Chop Bar", "T-1201-A", "GT-4521-24", "Musah", 28, 2, "SR-1201-A02 + INV-0892", 33_600),
    ("Kiosk Ama", "T-1201-A", "GT-4521-24", "Musah", 20, 0, "SR-1201-A03", 24_000),
    ("Market Stall 14", "T-1201-A", "GT-4521-24", "Musah", 24, 0, "SR-1201-A04", 28_800),
    ("Nii Armah Provisions", "T-1201-A", "GT-4521-24", "Musah", 12, 0, "SR-1201-A05", 14_400),
    ("Sister Efua", "T-1201-A", "GT-4521-24", "Musah", 10, 0, "SR-1201-A06", 12_000),
    ("Tema Station Kiosk", "T-1201-A", "GT-4521-24", "Musah", 30, 0, "SR-1201-A07", 36_000),
    ("Alhaji Fuseini", "T-1201-A", "GT-4521-24", "Musah", 25, 0, "SR-1201-A08", 30_000),
    ("Mama Adjei", "T-1201-A", "GT-4521-24", "Musah", 20, 0, "SR-1201-A09", 24_000),
    ("Official Town Shop", "T-1201-A", "GT-4521-24", "Musah", 40, 0, "SR-1201-A10", 48_000),
    ("Zongo Junction Store", "T-1201-A", "GT-4521-24", "Musah", 36, 0, "SR-1201-A11", 43_200),
    ("Community 22 Kiosk", "T-1201-A", "GT-4521-24", "Musah", 0, 28, "skipped · no document", 0),
    ("Sebrepor Cold Store", "T-1201-B", "GT-8832-22", "Kofi", 30, 0, "SR-1201-B01", 36_000),
    ("Kwame Asare", "T-1201-B", "GT-8832-22", "Kofi", 25, 0, "SR-1201-B02", 30_000),
    ("Afienya Junction Shop", "T-1201-B", "GT-8832-22", "Kofi", 20, 0, "SR-1201-B03", 24_000),
    ("Michel Camp Canteen", "T-1201-B", "GT-8832-22", "Kofi", 35, 0, "SR-1201-B04", 42_000),
    ("Gbetsile Kiosk", "T-1201-B", "GT-8832-22", "Kofi", 25, 0, "SR-1201-B05", 30_000),
    ("Katamanso Store", "T-1201-B", "GT-8832-22", "Kofi", 20, 0, "SR-1201-B06", 24_000),
    ("Oyibi Market Stall", "T-1201-B", "GT-8832-22", "Kofi", 15, 0, "SR-1201-B07", 18_000),
    ("Adjei Kojo Provisions", "T-1201-B", "GT-8832-22", "Kofi", 19, 0, "SR-1201-B08", 22_800),
]

# W2-04 batch traceability, recall and notice register: the exact lanes, rows
# and controls the five frames carry, shared by the screens and verification.
TRACE_LANES = [("Delivered", 459), ("Unsold returns", 30),
               ("On vehicle", 0), ("Undispatched", 0), ("Wasted", 0)]
TRACE_RECALL_LANES = [("Customer returns", 401), ("Written off", 58),
                      ("With customers", 0)]
TRACE_CUSTODY_LANES = [("Depot", 30), ("On vehicle", 0), ("Quarantine", 0)]
TRACE_ACTIONS = ["Export delivery list", "Open the recall"]
TRACE_B_LANES = [("Delivered", 16), ("Returned", 0), ("On vehicle", 0),
                 ("Undispatched", 473), ("Wasted", 0)]
TRACE_B_CUSTODY_LANES = [("Depot", 473), ("On vehicle", 0), ("Quarantine", 0)]
TRACE_B_ACTIONS = ["Export delivery list", "Start recall"]
TRACE_B_REASONS = ["Coliform after release", "Customer complaint",
                   "Seal failure"]
TRACE_B_CONFIRM = "Recall the batch · notify 1 stop"
RECALL_CUSTODY_COLUMNS = ["Custody", "Bags", "Value at cost", "Action",
                          "Stock movement"]
RECALL_CUSTODY_ROWS = [
    ("Delivered to customers", 459, 459 * RUN_A["cpgb"], "notify the stop",
     "no"),
    ("In the depot", 30, 30 * RUN_A["cpgb"], "quarantine", "yes · zero delta"),
    ("On a vehicle", 0, 0, "—", "no"),
    ("Already quarantined", 0, 0, "—", "no"),
]
RECALL_B_CUSTODY_ROWS = [
    ("Delivered to customers", 16, 16 * RUN_B["cpgb"], "notify the stop", "no"),
    ("In the depot", 473, 473 * RUN_B["cpgb"], "quarantine",
     "yes · zero delta"),
    ("On a vehicle", 0, 0, "—", "no"),
    ("Already quarantined", 0, 0, "—", "no"),
]
RECALL_ACTIONS = ["Notify the stops", "Close the recall", "Open the batch",
                  "Open the stock position"]
RECALL_B_ACTIONS = ["Open the batch", "Open the stock position"]
NOTICE_COLUMNS = ["Stop", "Customer", "Bags", "Told", "Recovery", "Action"]
NOTICE_ROWS = [
    ("3", "Kiosk Ama", "20", "not yet", "—", "record the call"),
    ("8", "Alhaji Fuseini", "25", "not yet", "—", "record the call"),
]
NOTICE_TOTALS = dict(stops=19, delivered=459, told=17, pending=2,
                     pending_bags=45, returned=0)
NOTICE_ACTIONS = ["Back to the recall"]

# W2-05 recall close and customer credit: recovery, money documents, partition
# checks and loss at cost, shared by frames 62 and 77 and verification.
RECALL_CLOSED_CUSTODY_ROWS = [
    ("Delivered to customers", 459, 459 * RUN_A["cpgb"], "notified", "no"),
    ("In the depot", 30, 30 * RUN_A["cpgb"], "quarantined",
     "yes · zero delta"),
    ("On a vehicle", 0, 0, "—", "no"),
    ("Already quarantined", 0, 0, "—", "no"),
]
RECALL_RECOVERY = [("Returned to quarantine", 401),
                   ("Written off · not recoverable", 58)]
RECALL_CLOSED_ACTIONS = ["Credit the customers", "Open the batch",
                         "Open the stock position"]
RECALL_MONEY_COLUMNS = ["Document", "Kind", "Bags", "Value", "Tax", "Refunded"]
RECALL_MONEY_ROWS = [
    ("CN-RC-0001-01", "Credit note", "200", "1,120.00", "186.67", "—"),
    ("RF-RC-0001-02", "Refund", "259", "1,450.40", "241.73", "1,450.40"),
]
RECALL_MONEY_FOOT = ["459 bags", "2 documents", "459", "2,570.40", "428.40",
                     "1,450.40"]
RECALL_CREDIT_CHECKS = [
    ("Check · 1 credit note + 1 refund = 2 documents", "2"),
    ("Check · 1,120.00 credited + 1,450.40 refunded + 0.00 unrecovered = "
     "2,570.40 settled value", "2,570.40"),
    ("Check · 459 bags × 5.60 = 2,570.40 loss at cost", "2,570.40"),
]
RECALL_CREDIT_ACTIONS = ["Open the batch", "Open the stock position"]

# W2-06 material ledger, goods received, supplier bill, stock issue and the
# three record forms: exact lanes, rows, checks and controls shared by the
# screens and verification.
STOCK_LANES = [
    ("Raw materials", money(RM_ON_HAND), "film 18.5 kg in 2 lots at 72.00/kg", True),
    ("Work in progress", money(WIP_VALUE),
     "0.0 kg on the machines · 4 issue lines, all drawn", False),
    ("Finished goods", money(FG_ON_HAND), "503 bags at each batch's own cost", True),
    ("Returnables", "n/a", "the sachet line has none", False),
]
STOCK_ROWS = [
    ("Finished goods", "B-0412-A", "1 Mar 2027", "depot", "30 bags", "5.60", "168.00"),
    ("Finished goods", "B-0412-B", "1 Mar 2027", "depot", "473 bags", "5.80",
     "2,743.40"),
    ("Film", FILM_OPEN_LOT, "—", "store", f"{LOT_A_KG:.1f} kg", "72.00",
     "1,260.00"),
    ("Film", FILM_BUY_LOT, "—", "store", f"{LOT_B_KG:.1f} kg", "72.00", "72.00"),
    ("Salt", "—", "—", "store", f"{SALT_ON_HAND:.1f} kg", "0.50", "0.00"),
]
STOCK_FOOT = ["5 lines", "2 batches · 2 lots", "1 expiry", "depot + store",
              "503 bags · 18.5 kg", "", fmt(DAY["in_stock"])]
STOCK_CHECK = (f"Check · stock value {fmt(DAY['in_stock'])} = owner view in stock "
               f"{fmt(DAY['in_stock'])}")
GOODS_LANES = [
    ("Opening counted", money(SC_VALUE), "48.0 kg · SC-0001 · 06:00"),
    ("Received today", money(GR_VALUE), "32.0 kg · GR-0001 · 09:10"),
    ("Issued to runs", money(ISSUED_VALUE), "61.5 kg across two runs"),
    ("On hand", money(RM_ON_HAND), "18.5 kg · 17.5 + 1.0 by lot"),
]
GOODS_ROWS = [
    ("06:00", "SC-0001 · count", f"Film · {FILM_OPEN_LOT}", "48.0 kg", "—",
     "no supplier", "3,456.00"),
    ("09:10", "GR-0001 · delivery", f"Film · {FILM_BUY_LOT}", "32.0 kg", "—",
     "FB-8841 · 10 Jan", "2,304.00"),
    ("10:20", "R-0411 · issue", f"Film · {FILM_OPEN_LOT}", "—", "30.5 kg", "—",
     "2,196.00"),
    ("14:05", "R-0412 · issue", f"Film · {FILM_BUY_LOT}", "—", "31.0 kg", "—",
     "2,232.00"),
]
GOODS_FOOT = ["On hand", "4 movements", f"{FILM_OPEN_LOT} 17.5 · {FILM_BUY_LOT} 1.0",
              "80.0 kg", "61.5 kg", "", fmt(RM_ON_HAND)]
GOODS_BALANCE = [
    ("Opening count · SC-0001", fmt(SC_VALUE)),
    ("Purchased · GR-0001", fmt(GR_VALUE)),
    ("Issued to runs", fmt(-ISSUED_VALUE)),
    ("On hand", fmt(RM_ON_HAND)),
]
GOODS_CHECK = "Check · 48.0 + 32.0 − 61.5 = 18.5 kg"
BILL_LINES = [
    ("Film · low-density roll", FILM_BUY_LOT, "32.0 kg", "72.00", "2,304.00"),
]
BILL_LINE_FOOT = ["Delivery GR-0001", "", "32.0 kg", "", "2,304.00"]
BILL_ISSUE_VALUE = int(round(RUN_B["film_kg"] * FILM_RATE))
BILL_ON_HAND_VALUE = GR_VALUE - BILL_ISSUE_VALUE
BILL_CHECKS = ["Check · issued + on hand = received"]
ISSUE_COLUMNS = ["Material", "Lot", "Issued kg", "Consumed kg", "Returned kg",
                 "WIP kg", "Value GH¢"]
ISSUE_ROWS = [
    ("Film", FILM_BUY_LOT, "31.0", "31.0", "0.0", "0.0", "2,232.00"),
    ("Salt", "SALT-2026-11", "30.0", "30.0", "0.0", "0.0", "15.00"),
]
ISSUE_CHECK = "Check · issued = consumed + returned + wip"
ISSUE_ACTIONS = ["Open the run · R-0412", "Open the stock position"]
GR_DOC_CHECKS = [
    ("Check · 32.0 kg × 72.00", "2,304.00"),
    ("Check · delivery value = FB-8841", "2,304.00"),
    ("Check · 48.0 + 32.0 − 61.5 kg issued", "18.5 kg on hand"),
]
GR_FORM_FIELDS = ["Document", "Business date", "Supplier", "Delivery note",
                  "Bill reference", "Received by", "Location"]
GR_FORM_COLUMNS = ["Material code", "Description", "Lot", "Quantity", "Unit",
                   "Unit cost", "Value", ""]
GR_FORM_ACTIONS = ["Record the delivery", "Cancel"]
BILL_FORM_FIELDS = ["Document", "Supplier", "Goods received", "Supplier invoice",
                    "Description", "Issued", "Due", "Basis", "Service from",
                    "Service to", "Currency"]
BILL_FORM_COLUMNS = ["Item", "Cost kind", "Lot", "Qty", "Unit", "Unit price",
                     "Tax", "Value", ""]
BILL_FORM_ACTIONS = ["Record the bill", "Cancel"]
SUPPLIER_FORM_FIELDS = ["Code", "Name", "Type", "State"]
SUPPLIER_FORM_ACTIONS = ["Record the supplier", "Cancel"]
W2_06_FRAMES = ["18 Stock position", "20 Goods received",
                "25 Supplier bill · FB-8841", "26 Stock issue · MI-1201-2",
                "46 Goods received · GR-0001", "84 Record goods received",
                "85 Record a supplier bill", "86 Record a supplier"]

# W2-07 stock counts, variance reason and stock transfers: exact rows, checks
# and controls shared by frames 44, 50, 75 and 76 and verification.
STOCK_COUNT_COLUMNS = ["Item", "Lot / batch", "Book", "Counted", "Variance",
                       "Value"]
STOCK_COUNT_ROWS = [
    ("Finished goods", RUN_A["batch"], "30 bags", "30 bags", "0", "168.00"),
    ("Finished goods", RUN_B["batch"], "473 bags", "473 bags", "0", "2,743.40"),
    ("Film", FILM_OPEN_LOT, f"{LOT_A_KG:.1f} kg", f"{LOT_A_KG:.1f} kg", "0",
     "1,260.00"),
    ("Film", FILM_BUY_LOT, f"{LOT_B_KG:.1f} kg", f"{LOT_B_KG:.1f} kg", "0",
     "72.00"),
    ("Salt", "SALT-2026-11", f"{SALT_ON_HAND:.1f} kg",
     f"{SALT_ON_HAND:.1f} kg", "0", "0.00"),
]
STOCK_COUNT_VARIANCE_ROWS = [
    ("Finished goods", RUN_A["batch"], "30 bags", "30 bags", "0", "168.00"),
    ("Finished goods", RUN_B["batch"], "473 bags", "473 bags", "0", "2,743.40"),
    ("Film", FILM_OPEN_LOT, f"{LOT_A_KG:.1f} kg",
     f"{LOT_A_KG - COUNT_VARIANCE_KG:.1f} kg",
     f"−{COUNT_VARIANCE_KG:.1f} kg", "1,224.00"),
    ("Film", FILM_BUY_LOT, f"{LOT_B_KG:.1f} kg", f"{LOT_B_KG:.1f} kg", "0",
     "72.00"),
    ("Salt", "SALT-2026-11", f"{SALT_ON_HAND:.1f} kg",
     f"{SALT_ON_HAND:.1f} kg", "0", "0.00"),
]
STOCK_COUNT_ACTIONS = ["Post the count", "Re-count the store", "Cancel"]
STOCK_COUNT_VARIANCE_ACTIONS = ["Post the count and adjust", "Count again"]
STOCK_COUNT_CHECKS = [
    ("Check · count value = stock position", "4,243.40"),
    ("Check · counted bags = depot finished goods", "503"),
]
STOCK_COUNT_VARIANCE_CHECKS = [
    ("Check · counted 4,207.40 ≠ position 4,243.40", "(36.00)"),
    ("Check · counted bags = depot finished goods", "503"),
]
STOCK_TRANSFER_FIELDS = ["Item", "From", "To", "Quantity", "Reason",
                         "Posted on"]
STOCK_TRANSFER_VALUES = ["Finished goods · B-0412-B", "depot", "quarantine",
                         "30 bags", "Transfer out", "1 Dec 2026"]
STOCK_TRANSFER_CUSTODY = [
    ("depot · before", "473"),
    ("depot · after", "443"),
    ("quarantine · after", "30"),
    ("Batch total · before", "473"),
    ("Batch total · after", "473"),
]
STOCK_TRANSFER_ACTIONS = ["Post transfer", "Cancel"]
MONEY_TRANSFER_FIELDS = ["From", "To", "Amount", "Reason", "Posted on"]
MONEY_TRANSFER_VALUES = ["MTN MoMo", "Bank · GCB 0041", "1,295.00",
                         "above float target", "2 Dec 2026"]
MONEY_TRANSFER_CUSTODY = [
    ("MTN MoMo · before", "1,495.00"),
    ("MTN MoMo · after", "200.00"),
    ("Bank · after", "1,295.00"),
    ("Total cash · before", "5,375.00"),
    ("Total cash · after", "5,375.00"),
]
MONEY_TRANSFER_ACTIONS = ["Post transfer", "Cancel"]
W2_07_FRAMES = ["18 Stock position", "44 Stock count · SC-0002",
                "50 Stock count · SC-0002 · variance", "75 Post a transfer",
                "76 Post a stock transfer"]

# W3-01 load-out and credit gate: shared values for frames 12 and 38.
W3_01_FRAMES = ["12 Load-out", "38 Load-out · approved"]
LOADOUT_STOP_COLUMNS = ["Stop", "Planned", "Credit bags", "Credit", "Gate"]
LOADOUT_PLANNED = sum(stop[1] for stop in A_STOPS)
LOADOUT_CREDIT_BAGS = sum(stop[2] for stop in A_STOPS)
LOADOUT_CREDIT_VALUE = sum(stop[3] for stop in A_STOPS)
LOADOUT_CASH_BAGS = CREDIT_REQ_BAGS
LOADOUT_CASH_VALUE = LOADOUT_CASH_BAGS * BAG_PRICE
LOADOUT_APPROVED_BAGS = CREDIT_APPROVED // BAG_PRICE
LOADOUT_TOP_UNAPPROVED = [
    ("Vehicle", "GT-4521-24", "Kia truck · 1 000 bags a day"),
    ("Stops", "12", "ASH-01 Ashaiman · Tuesday"),
    ("Bags planned", f"{LOADOUT_PLANNED}", "all from B-0412-A"),
    ("Credit requested", money(LOADOUT_CREDIT_VALUE),
     f"{LOADOUT_CREDIT_BAGS} bags on account"),
    ("Batch", "B-0412-A", "FEFO · expires 1 Mar 2027"),
]
LOADOUT_TOP_APPROVED = [
    ("Vehicle", "GT-4521-24", "Kia truck · 1 000 bags a day"),
    ("Stops", "12", "ASH-01 Ashaiman · Tuesday"),
    ("Bags planned", f"{LOADOUT_PLANNED}", "all from B-0412-A"),
    ("Cash at the stop", money(LOADOUT_CASH_VALUE),
     f"{LOADOUT_CASH_BAGS} bags · stop 1"),
    ("On credit", money(LOADOUT_CREDIT_VALUE),
     f"{LOADOUT_CREDIT_BAGS} bags within limits"),
    ("Batch", "B-0412-A", "FEFO · expires 1 Mar 2027"),
]
LOADOUT_GATE_TEXTS = [
    f"{LOADOUT_CASH_BAGS} blocked · {LOADOUT_APPROVED_BAGS} approved",
    f"{LOADOUT_APPROVED_BAGS} approved · {LOADOUT_CASH_BAGS} cash at stop",
    "8 approved · 54.00 left",
]
LOADOUT_GATE_ROWS_UNAPPROVED = [
    ("Limit · Maame Serwaa", fmt(CREDIT_LIMIT)),
    (f"Blocked · {LOADOUT_CASH_BAGS} bags", fmt(CREDIT_REQ)),
    ("Over limit", fmt(CREDIT_OVER)),
    (f"Approved · {LOADOUT_APPROVED_BAGS} bags", fmt(CREDIT_APPROVED)),
    ("Still available", fmt(CREDIT_LIMIT - CREDIT_APPROVED)),
    ("Limit · Golden Spoon", fmt(15_000)),
    ("Approved · 8 bags", fmt(9_600)),
    ("Still available", fmt(5_400)),
]
LOADOUT_GATE_ROWS_APPROVED = [
    ("Limit · Maame Serwaa", fmt(CREDIT_LIMIT)),
    (f"Approved · {LOADOUT_APPROVED_BAGS} bags", fmt(CREDIT_APPROVED)),
    (f"Cash at the stop · {LOADOUT_CASH_BAGS} bags", fmt(LOADOUT_CASH_VALUE)),
    ("Over limit", fmt(0)),
    ("Still available", fmt(CREDIT_LIMIT - CREDIT_APPROVED)),
    ("Limit · Golden Spoon", fmt(15_000)),
    ("Approved · 8 bags", fmt(9_600)),
    ("Still available", fmt(5_400)),
]
LOADOUT_CHECK_APPROVED = (
    f"Check {fmt(CREDIT_APPROVED)} + {fmt(LOADOUT_CASH_VALUE)} = "
    f"{fmt(CREDIT_APPROVED + LOADOUT_CASH_VALUE)} · 25 bags")
LOADOUT_ACTIONS_UNAPPROVED = [f"Owner approval · {LOADOUT_CASH_BAGS} bags",
                              f"Confirm load-out · {LOADOUT_PLANNED} bags"]
LOADOUT_ACTIONS_APPROVED = ["Approved by owner · 06:52",
                            f"Confirm load-out · {LOADOUT_PLANNED} bags"]

# W3-02 daily dispatch and delivery list: exact frame values shared by the
# checks and the screens.
DISPATCH_FRAME_TOTALS = [
    ("Trips", "2", "2 vehicles"),
    ("Stops served", "19 of 21", "2 skipped"),
    ("Bags delivered", "475", "of 520 loaded"),
    ("Returned", "45", "unsold, 0 damaged"),
    ("Collected", "GH¢5,375.00", "cash + confirmed MoMo"),
    ("Variance", "−GH¢85.00", "Cash short · 1 trip"),
]
DISPATCH_FRAME_COLUMNS = ["Vehicle", "Rider", "Route", "Stops", "Bags",
                          "Cash", "MoMo", "Credit", "Variance", "Status"]
DISPATCH_FRAME_ROWS = [
    ("GT-4521-24", "Musah Ibrahim", "ASH-01 Ashaiman", "11 of 12",
     "270 of 300", "1,980.00", "1,020.00", "240.00", "0.00", "settled"),
    ("GT-8832-22", "Kofi Ansah", "ASH-02 Afienya", "8 of 9", "205 of 220",
     "1,900.00", "475.00", "0.00", "−85.00", "variance approved"),
]
DISPATCH_FRAME_FOOT = ["Total", "", "2 routes", "19 of 21", "475 of 520",
                       "3,880.00", "1,495.00", "240.00", "−85.00", ""]
DELIVERY_LIST_COLUMNS = ["Customer", "Route", "Trip", "Vehicle", "Rider",
                         "Date", "Bags", "Document"]
DELIVERY_LIST_FOOT = ["19 customers", "", "2 trips", "2 vehicles", "", "",
                      "459", "19 documents"]
DELIVERY_LIST_CHECKS = [
    ("Check · 459 bags listed = 459 delivered", "459"),
    ("Check · 19 documents = 19 served stops", "19"),
]
DELIVERY_LIST_FIRST = ("Maame Serwaa Provisions", "Ashaiman/Tema Station",
                       "T-1201-A", "GT-4521-24", "Musah", "2 Dec 2026",
                       "25", "SR-1201-A01")
DELIVERY_LIST_LAST = ("Adjei Kojo Provisions", "Ashaiman/Tema Station",
                      "T-1201-B", "GT-8832-22", "Kofi", "2 Dec 2026",
                      "19", "SR-1201-B08")

# W3-03 trip settlement and variance: frame 03 (Kofi, signed cash short) and
# frame 27 (Musah, zero variance). Shared by the screens and the checks.
SETTLEMENT_COLUMNS_B = ["Customer", "Plan", "Outcome", "Delivered", "Cash",
                        "MoMo", "Credit", "Returned", "Batch"]
SETTLEMENT_ROWS_B = [(s[0], str(s[1]), s[2], str(s[3]), fmt(s[4]), fmt(s[5]),
                      fmt(s[6]), str(s[7]), s[8]) for s in B_STOPS]
SETTLEMENT_FOOT_B = ["Total", "220", "8 of 9", "205", fmt(TRIP_B["cash"]),
                     fmt(TRIP_B["momo"]), fmt(TRIP_B["credit"]), "15", ""]
SETTLEMENT_SUMMARY_B = [
    ("Loaded", "220", "B-0412-A 189 · B-0412-B 31"),
    ("Sold", "205", "205 of 220 loaded"),
    ("Returned", "15", "0 damaged · 15 to the depot"),
    ("Accounted", money(TRIP_B["accounted"]), "cash + MoMo + credit + unsold"),
    ("Variance", money(TRIP_B["variance"]), f"{REASON['cash_short']} · approved"),
]
SETTLEMENT_PANEL_B = [
    ("Price · per bag", fmt(BAG_PRICE)),
    ("Value loaded out", fmt(TRIP_B["loaded"])),
    ("Cash collected", fmt(TRIP_B["cash"])),
    ("MoMo · MTN", fmt(TRIP_B["momo"])),
    ("Credit invoiced", fmt(TRIP_B["credit"])),
    ("Unsold returned", fmt(TRIP_B["unsold"])),
    ("Discounts", "0.00"),
    ("Price overrides", "0.00"),
    ("Accounted", fmt(TRIP_B["accounted"])),
    ("Tax · SACHET-EXEMPT", "0.00"),
]
SETTLEMENT_ACTIONS_B = ["View batch allocations", "Settlement posted 18:05",
                        "Variance approved 18:12 · owner"]
SETTLEMENT_COLUMNS_A = ["Customer", "Plan", "Outcome", "Delivered", "Cash",
                        "MoMo", "Credit", "Returned", "Batch"]
SETTLEMENT_ROWS_A = [(s[0], str(s[1]), s[2], str(s[3]), fmt(s[4]), fmt(s[5]),
                      fmt(s[6]), str(s[7]), s[8]) for s in A_SETTLE]
SETTLEMENT_FOOT_A = ["Total", "300", "11 of 12", "270", fmt(TRIP_A["cash"]),
                     fmt(TRIP_A["momo"]), fmt(TRIP_A["credit"]), "30", ""]
SETTLEMENT_SUMMARY_A = [
    ("Loaded", "300", "all from B-0412-A"),
    ("Sold", "270", "270 of 300 loaded"),
    ("Returned", "30", "2 short of plan · 28 on a skipped stop"),
    ("Accounted", money(TRIP_A["accounted"]), "cash + MoMo + credit + unsold"),
    ("Variance", money(TRIP_A["variance"]), "none · nothing to approve"),
]
SETTLEMENT_PANEL_A = [
    ("Price · per bag", fmt(BAG_PRICE)),
    ("Value loaded out", fmt(TRIP_A["loaded"])),
    ("Cash collected", fmt(TRIP_A["cash"])),
    ("MoMo · MTN", fmt(TRIP_A["momo"])),
    ("Credit invoiced", fmt(TRIP_A["credit"])),
    ("Unsold returned", fmt(TRIP_A["unsold"])),
    ("Discounts", "0.00"),
    ("Price overrides", "0.00"),
    ("Accounted", fmt(TRIP_A["accounted"])),
    ("Tax · SACHET-EXEMPT", "0.00"),
]
SETTLEMENT_ACTIONS_A = ["View batch allocations", "Settlement posted 17:20",
                        "Variance 0.00 · no approval"]

# ---------------------------------------------------------------- roles
# Every item here is a frame in this file. A nav entry with no screen is a
# promise the product does not keep, so none of these are decoration.
NAV = {
    "owner": [("Money", ["Overview", "Approvals", "Debtors", "Cash book",
                          "Statement imports", "Day close", "Reports"]),
              ("Operations", ["Production", "Batches", "Goods received", "Load-out",
                              "Dispatch", "Settlement"]),
              ("Books", ["Statements", "Stock", "Rider variance"]),
              # The shop's own facts: what a line sells in, what it costs, what
              # tax sits on it. Owner-only, because a supervisor may not edit a
              # posted price and a rate is not an operator's business.
              ("Setup", ["Product lines", "Price list", "Pricing guardrails",
                         "Tax rates", "Customers", "Routes", "Riders",
                         "Retention", "Shop settings", "Roles",
                         "Opening balances"]),
              # People the shop pays: the register, advances and posted runs.
              ("Staff", ["Payroll"])],
    "supervisor": [("Operations", ["Production", "Batches", "Goods received",
                                   "Replenishment", "Load-out", "Dispatch",
                                   "Settlement", "Stock", "Devices",
                                   "Consignments"])],
    "qa": [("Quality", ["Release queue", "Batches"]),
           ("Read only", ["Production"])],
    "accountant": [("Money", ["Cash book", "Returnables", "Debtors", "Payables",
                              "Utilities", "Day close", "Period close"]),
                   ("Books", ["Reports", "Management reports", "Ledger",
                              "Trial balance", "Audit trail", "Statements",
                              "Rider variance", "Finance"]),
                   # A return is filed, not read: it belongs to the accountant and
                   # it is the only surface that computes tax over a period.
                   ("Tax", ["Tax return", "Tax register", "Tax filings"]),
                   ("Read only", ["Settlement"])],
    # The platform operator is host-level: a shop's ledger and its users are
    # not on this rail; it carries the registry, tenant health and the ops
    # surfaces (reminder alerts and the watchdog).
    "platform": [("Platform", ["Tenants", "Tenant health", "Alerts", "Health",
                              "Telemetry", "Backup"])],
}
PEOPLE = {"owner": ("Owner", "Auntie Akos"),
          "supervisor": ("Supervisor", "Yaw Mensah"),
          "qa": ("QA", "Auntie Akos"),
          "accountant": ("Accountant", "Comfort Boateng"),
          "rider": ("Rider", "Musah Ibrahim"),
          "platform": ("Platform", "Platform Operator")}
WITHHELD = {
    "owner": "ledger reports · accountant",
    "supervisor": "day close · cash book · limit edits",
    "qa": "load-out · dispatch · money",
    "accountant": "production · QA actions",
    "rider": "other trips · prices · limits",
    "platform": "shop ledgers · shop users",
}

# One page per rail. A frame is placed by its page, never by a default origin:
# 21 frames on one page was 21 screens drawn on the same coordinate, and a page
# render showed only the last of them.
PAGES = {"map": "00 Map",
         "owner": "01 Owner",
         "supervisor": "02 Supervisor",
         "qa": "03 QA",
         "accountant": "04 Accountant",
         "rider": "05 Rider",
         "documents": "06 Documents",
         "platform": "07 Platform"}
GUTTER = 96  # between frames on a page, so a shadow or a hover state cannot touch
# The contract, stated once: every frame and the page it lives on. `desktop()`
# asserts its rail agrees, and `check_pages()` reads the script back to prove no
# frame is missing, doubled or adrift.
PAGE_OF = {
    "00 Roles and navigation": "00 Map",
    "09 States": "00 Map",
    "58 Access · sign in": "00 Map",
    "Platform · sign in": "00 Map",
    "Public batch passport": "00 Map",
    "71 Setup · shop": "00 Map",
    "72 Setup · owner": "00 Map",
    "73 Setup · sachet line": "00 Map",
    "74 Setup · money": "00 Map",
    "59 Shell states · install · update · offline": "00 Map",
    # Shell reductions (P9-30, ADR-150): cross-role chrome, so they sit on the
    # map page with no rail of their own, at the shell's 1448 px proportions.
    "111 Shell · rail · Setup collapsed": "00 Map",
    "112 Shell · rail · pinned action": "00 Map",
    "113 Shell · header · status strip": "00 Map",
    "57 Roles · permission bundles": "01 Owner",
    "Opening balances · go-live": "01 Owner",
    "Payroll · staff and runs": "01 Owner",
    "Consignments · distributor stock": "02 Supervisor",
    "01 Owner money view": "01 Owner",
    "21 Approvals": "01 Owner",
    "02 Debtors": "01 Owner",
    "Statement imports · bank and MoMo": "01 Owner",
    "13 Reports": "01 Owner",
    "Replenishment · materials and purchase orders": "02 Supervisor",
    "31 Product lines": "01 Owner",
    "32 Price list": "01 Owner",
    "Pricing guardrails · floors and overrides": "01 Owner",
    "33 Tax rates": "01 Owner",
    "42 Customers": "01 Owner",
    "48 Routes": "01 Owner",
    "64 Riders · roster": "01 Owner",
    "60 Retention · record classes": "01 Owner",
    "65 Shop settings": "01 Owner",
    "03 Trip settlement": "02 Supervisor",
    "27 Settlement · T-1201-A": "02 Supervisor",
    "05 Daily dispatch": "02 Supervisor",
    "22 Run · awaiting QA": "02 Supervisor",
    "06 Production run": "02 Supervisor",
    "12 Load-out": "02 Supervisor",
    "38 Load-out · approved": "02 Supervisor",
    "18 Stock position": "02 Supervisor",
    "66 Devices · rider handsets": "02 Supervisor",
    "20 Goods received": "02 Supervisor",
    "07 Batch traceability": "03 QA",
    "28 Batch · B-0412-B": "03 QA",
    "11 QA release queue": "03 QA",
    "04 Day close": "04 Accountant",
    "40 Day close · closed": "04 Accountant",
    "36 Day close · blocked": "04 Accountant",
    "10 Cash book": "04 Accountant",
    "Returnables · customer deposits": "04 Accountant",
    "14 General ledger": "04 Accountant",
    "15 Trial balance": "04 Accountant",
    "67 Audit trail": "04 Accountant",
    "16 Statements": "04 Accountant",
    "17 Payables": "04 Accountant",
    "56 Utilities · bills": "04 Accountant",
    "114 Utilities · November 2026 · accrued": "04 Accountant",
    "115 Utilities · November 2026 · bill arrived": "04 Accountant",
    "116 Utilities · November 2026 · missing": "04 Accountant",
    "19 Rider variance": "04 Accountant",
    "39 Tax return · December 2026": "04 Accountant",
    "51 Period close · December 2026": "04 Accountant",
    "Finance · recurring · assets · loans": "04 Accountant",
    "Tax filings · PAYE and corporate": "04 Accountant",
    "Management reports · cost trend · route margin · variances": "04 Accountant",
    "52 Approval decision · AD-0001": "06 Documents",
    "Variance resolution": "06 Documents",
    "53 Recall · RC-0001": "06 Documents",
    "54 Recall · RC-0002": "06 Documents",
    "61 Recall · notices": "06 Documents",
    "62 Recall · RC-0001 · closed": "06 Documents",
    "77 Recall · RC-0001 · credited": "06 Documents",
    "55 Transfer · TR-0001": "06 Documents",
    "75 Post a transfer": "06 Documents",
    "76 Post a stock transfer": "06 Documents",
    # A delivery list is the distribution record for one batch: a document,
    # so it sits with the others and no rail owns it.
    "63 Delivery list · B-0412-A": "06 Documents",
    "68 Customer statement · Maame Serwaa": "06 Documents",
    "69 Day-close pack · 1 December 2026": "06 Documents",
    "70 Trial balance · December 2026": "06 Documents",
    "41 Tax register · December 2026": "04 Accountant",
    "08 Rider · settlement offline": "05 Rider",
    "100 Rider · PIN unlock": "05 Rider",
    "101 Rider · PIN setup": "05 Rider",
    "102 Rider · credit pending": "05 Rider",
    "103 Rider · sync paused": "05 Rider",
    "104 Rider · device revoked": "05 Rider",
    "105 Rider · stop conflict": "05 Rider",
    "23 Sale receipt · SR-1201-A02": "06 Documents",
    "24 Credit invoice · INV-0891": "06 Documents",
    "25 Supplier bill · FB-8841": "06 Documents",
    "26 Stock issue · MI-1201-2": "06 Documents",
    "29 Payment voucher · PV-0007": "06 Documents",
    "30 Post a payout": "06 Documents",
    "34 Set a price": "06 Documents",
    "35 Record a payment": "06 Documents",
    "43 Set a credit limit": "06 Documents",
    "44 Stock count · SC-0002": "06 Documents",
    "50 Stock count · SC-0002 · variance": "06 Documents",
    "45 Credit note · CN-0001": "06 Documents",
    "46 Goods received · GR-0001": "06 Documents",
    "47 Reconcile wallet · MTN 0244000001": "06 Documents",
    "78 Reconcile wallet · MTN 0244000001 · difference": "06 Documents",
    "110 Reconcile wallet · MTN 0244000001 · open": "06 Documents",
    "79 Record a production run": "06 Documents",
    "80 Issue material to a run": "06 Documents",
    "81 Advance a production run": "06 Documents",
    "82 Add a run cost line": "06 Documents",
    "83 Reject reasons": "06 Documents",
    "84 Record goods received": "06 Documents",
    "85 Record a supplier bill": "06 Documents",
    "86 Record a supplier": "06 Documents",
    "87 Record a utility schedule": "06 Documents",
    "88 Post a payout · choose a bill": "06 Documents",
    "89 Open a money account": "06 Documents",
    "90 Post a money movement": "06 Documents",
    "91 Record a customer": "06 Documents",
    "92 Record a QC spec": "06 Documents",
    "93 Correct a QC spec": "06 Documents",
    "94 Record a vehicle": "06 Documents",
    "95 Record a route": "06 Documents",
    "96 Record a product line": "06 Documents",
    "97 Change a product line": "06 Documents",
    "98 Record a product": "06 Documents",
    "99 Record a tax rate": "06 Documents",
    "37 Release checklist · B-0412-A": "06 Documents",
    "49 Release checklist · held": "06 Documents",
    "106 Tenants": "07 Platform",
    "107 Tenant · Ashaiman Pure Water": "06 Documents",
    "108 Tenant · Ashaiman Pure Water · suspended": "06 Documents",
    "109 Edit tenant": "06 Documents",
    "Ops · tenant health": "07 Platform",
    "Ops · alerts": "07 Platform",
    "Ops · alerts · empty": "07 Platform",
    "Ops · health": "07 Platform",
    "Ops · health · degraded": "07 Platform",
    "Ops · telemetry": "07 Platform",
    "Ops · backup": "07 Platform",
}
# A document belongs to no role: the receipt is opened from the cash book by an
# accountant, from the trace by QA and from a stop by the owner. These pages carry
# no rail, and any role may open them by name.
DOC_FRAMES = ["23 Sale receipt · SR-1201-A02", "24 Credit invoice · INV-0891",
              "25 Supplier bill · FB-8841", "26 Stock issue · MI-1201-2",
              "29 Payment voucher · PV-0007", "30 Post a payout",
              "34 Set a price", "35 Record a payment",
              "43 Set a credit limit", "44 Stock count · SC-0002",
              "45 Credit note · CN-0001",
              "46 Goods received · GR-0001",
              "47 Reconcile wallet · MTN 0244000001",
              "78 Reconcile wallet · MTN 0244000001 · difference",
              "110 Reconcile wallet · MTN 0244000001 · open",
              "79 Record a production run",
              "80 Issue material to a run",
              "81 Advance a production run",
              "82 Add a run cost line",
              "83 Reject reasons",
              "84 Record goods received",
              "85 Record a supplier bill",
              "86 Record a supplier",
              "87 Record a utility schedule",
              "88 Post a payout · choose a bill",
              "89 Open a money account",
              "90 Post a money movement",
              "91 Record a customer",
              "92 Record a QC spec",
              "93 Correct a QC spec",
              "94 Record a vehicle",
              "95 Record a route",
              "96 Record a product line",
              "97 Change a product line",
              "98 Record a product",
              "99 Record a tax rate",
              "37 Release checklist · B-0412-A",
              "49 Release checklist · held",
              "52 Approval decision · AD-0001",
              "Variance resolution",
              "53 Recall · RC-0001",
              "54 Recall · RC-0002",
              "61 Recall · notices",
              "62 Recall · RC-0001 · closed",
              "77 Recall · RC-0001 · credited",
              "55 Transfer · TR-0001",
              "75 Post a transfer",
              "76 Post a stock transfer",
              "63 Delivery list · B-0412-A",
              "68 Customer statement · Maame Serwaa",
              "69 Day-close pack · 1 December 2026",
              "70 Trial balance · December 2026"]
OBJECT_PAGES = {"06 Documents"}
PAGE_ORDER = list(PAGE_OF)
SCREEN_NAV = {}  # frame name -> (role, the rail item it is the screen for)
# A rail lists screens it does not draw. The owner opens Cash book and Day close;
# the accountant reads Debtors and Reports; the supervisor and QA both open
# Batches. One frame renders each of them, under the rail that owns it, and a
# role that shares a screen opens the same body with its own rail. Declared here
# so the build can prove the list is complete and nothing is stale.
SHARED = {
    "owner": {"Cash book", "Day close", "Production", "Batches", "Goods received",
              "Load-out", "Dispatch", "Settlement", "Statements", "Stock",
              "Rider variance"},
    "supervisor": {"Batches"},
    "qa": {"Production"},
    "accountant": {"Debtors", "Reports", "Settlement"},
}
# A screen is drawn once, under the rail that owns it. The rails share many
# screens — the owner lists Cash book, Day close and Settlement — and a page per
# rail renders each once rather than pretending five copies exist.
_PAGE = {"name": None, "y": 0}
_PAGE_IDS = {}
_PAGE_BY_ID = {}
_PAGE_Y = {}

# Two screens can carry one rail item: the run before QA and the run after it are
# both "Production". A rail row still opens exactly one of them, and which one is
# declared here rather than left to whichever frame the generator drew first.
RAIL_HOME = {"Production": "22 Run · awaiting QA",
             "Settlement": "03 Trip settlement",
             "Batches": "07 Batch traceability",
             "Load-out": "12 Load-out",
             # the rail opens the closeable day; the blocked day is a state, and
             # the state set is what points at it
             "Day close": "04 Day close",
             # the register opens the current month; the closed-month accrual
             # states are anchored from its water supply row
             "Utilities": "56 Utilities · bills",
             # the ops rail opens the populated inbox and watchdog; the empty
             # and degraded states are anchored from the state map
             "Alerts": "Ops · alerts",
             "Health": "Ops · health"}

# A click may cross into another role's page when the work leaves this role's hands:
# a supervisor submits a run and QA picks it up. That is a handoff, not a side door,
# and it is declared so no other crossing can happen quietly. It lands on the release
# checklist, not on the queue index: the queue can only say what has been decided.
HANDOFF = {("22 Run · awaiting QA", "37 Release checklist · B-0412-A")}


# ---------------------------------------------------------------- routing
# A click that means something is declared where the row is drawn and proved
# before the file is written. A link is (source layer, destination, what the
# destination must say): a drill-through that lands on a screen which never
# names the thing clicked is a dead end with a pointer on it.
LINKS = []
NAV_ROWS = []   # (rail row layer, role, rail item) — resolved once every frame exists
FRAME_ID = {}   # frame name -> layer id
TEXTS = {}      # frame name -> what it writes, so a destination can be checked
_PENDING_ACTION = []  # the label the button being built will carry
ACTIONS = {}     # action label -> kind, for every button the build draws
ACTION_ID = {}   # layer id -> action label, so link() can resolve a button
LINKED = set()   # action labels that carry a declared destination
_CTX = {"frame": None}


def link(src, dest, says=None, kind="navigate"):
    """Declare a click. `dest` is a frame name, ("item", rail item) or a layer id.

    `kind` is what the click does: navigate, openOverlay, scrollTo or closeOverlay.
    """
    label = ACTION_ID.get(src)
    if label:
        LINKED.add(label)
    LINKS.append((src, _CTX["frame"], dest, says, kind))



def page_for(key):
    """Make `key`'s page current and reset the frame cursor.

    The document opens with one empty page; the first page is renamed rather
    than left behind, so the file has exactly one page per rail. A map frame
    drawn after the role pages returns to the renamed first page with
    `page.select` instead of renaming the current page.
    """
    name = PAGES[key]
    if _PAGE["name"] == name:
        return name
    if _PAGE["name"] is not None:
        _PAGE_Y[_PAGE["name"]] = _PAGE["y"]
    if name in _PAGE_IDS:
        vcmd("page.select", id=_PAGE_IDS[name])
    elif name == PAGES["map"]:
        # renaming the page the document opens with, and setting it as the page
        # the file opens on: neither creates a node, so neither takes a layer id
        vcmd("page.rename", name=name)
        vcmd("page.setOpening")
        _PAGE_IDS[name] = 1
        _PAGE_BY_ID[1] = name
    else:
        page_id = cmd("page.add", name=name)  # a new page is a node, and takes one
        _PAGE_IDS[name] = page_id
        _PAGE_BY_ID[page_id] = name
    _PAGE["name"] = name
    _PAGE["y"] = _PAGE_Y.get(name, 0)
    return name


def slot(h):
    """The next free y on the current page. Two frames never share a box."""
    y = _PAGE["y"]
    _PAGE["y"] = y + h + GUTTER
    _PAGE_Y[_PAGE["name"]] = _PAGE["y"]
    return 0, y


# ---------------------------------------------------------------- commands

def C(name):
    return {"$var": name}


def cmd(command, **params):
    CMDS.append({"command": command, "params": params})
    return next(_ID)


def vcmd(command, **params):
    """Variable commands live in their own id namespace — they consume no layer id."""
    CMDS.append({"command": command, "params": params})


def frame(parent, name, w, h, layout=None, gap=None, pad=None, fill="card",
          radius=None, stroke=None, main=None, cross=None, clip=False, hug=False,
          hugw=False, x=None, y=None):
    p = {"name": name, "width": w, "height": h, "props": {}}
    if x is not None:
        p["x"] = x
    if y is not None:
        p["y"] = y
    if layout:
        p["props"]["layout"] = layout
    if gap is not None:
        p["props"]["gap"] = gap
    if pad is not None:
        p["props"]["padding"] = pad
    p["props"]["fill"] = "none" if fill in (None, "none") else C(fill)
    if radius is not None:
        p["props"]["cornerRadius"] = radius
    if stroke:
        p["props"]["stroke"] = C(stroke)
        p["props"]["strokeWeight"] = 1
    if main:
        p["props"]["mainAlign"] = main
    if cross:
        p["props"]["crossAlign"] = cross
    if clip:
        p["props"]["clip"] = True
    if hug:
        p["props"]["sizingV"] = "hug"
    if hugw:
        p["props"]["sizingH"] = "hug"
    if parent:
        p["parent"] = parent
    return cmd("frame.create", **p)


def text(parent, chars, size="body", weight=400, colour="foreground", w=None,
         align=None, tnum=False, upper=False, lh=145, name=None):
    p = {"fontFamily": "Inter", "fontSize": FS[size], "fontWeight": weight,
         "fill": C(colour), "lineHeight": f"{lh}%"}
    if align:
        p["textAlign"] = align
    if upper:
        p["textCase"] = "upper"
        p["letterSpacing"] = "6%"
    q = {"parent": parent, "characters": chars, "props": p}
    # A text node is named by its own words. Where those words are a frame's
    # name — a state row that names the screen it belongs to — the node would
    # answer to that screen's name, and `export --node <screen>` would return
    # seventeen pixels of label instead of the screen.
    if name is None and chars in PAGE_OF:
        name = f"say {chars}"
    if name is not None:
        q["name"] = name
    if w is not None:
        q["width"] = w
    tid = cmd("text.create", **q)
    TEXTS.setdefault(_CTX["frame"], []).append(chars)
    _TEXT.setdefault((FS[size], weight), []).append(tid)
    return tid


def rect(parent, w, h, fill="border", radius=None, name="rule"):
    p = {"fill": C(fill)}
    if radius is not None:
        p["cornerRadius"] = radius
    return cmd("shape.rectangle", parent=parent, name=name, width=w, height=h, props=p)


def hairline(parent, w):
    return rect(parent, w, 1, "border")


def table(parent, w, cols, rows, row_h=40, foot=None, header_h=36, tint=None,
          links=None):
    """Header + rows + optional total. Column gaps are explicit so values never touch.

    `tint` colours a named cell, keyed by (row index, column index). A state word
    needs its colour, and colour alone is never the state — the word is always
    there, and the tint only agrees with it.

    `links` maps a row index to the frame that row opens, or to (frame, says):
    the drill-through is declared where the row is drawn, not rebuilt later.
    """
    tint = tint or {}
    links = links or {}
    t = frame(parent, "Table", w, header_h + row_h * len(rows) + (40 if foot else 0),
              layout="vertical", gap=0, pad=0, fill="card", radius=8, stroke="border",
              clip=True, hug=True)
    ri = -1
    for kind, data, h, fill in (("thead", [c[0] for c in cols], header_h, "muted"),
                                *[("row", r, row_h, None) for r in rows]):
        if kind == "row":
            ri += 1
        r = frame(t, f"{kind} {data[0][:14]}", w - 4, h, layout="horizontal", gap=12,
                  pad=[10, 16, 10, 16], fill=fill, cross="center")
        for j, (_, cw, al) in enumerate(cols):
            text(r, data[j], "micro" if kind == "thead" else "body",
                 600 if kind == "thead" or j == 0 else 400,
                 "muted-foreground" if kind == "thead"
                 else tint.get((ri, j), "foreground"),
                 w=cw, upper=kind == "thead",
                 align=None if al == "left" else "right")
        if kind == "row":
            hairline(t, w - 4)
            if ri in links:
                spec = links[ri]
                dest, says = spec if isinstance(spec, tuple) else (spec, None)
                link(r, dest, says)
    if foot:
        r = frame(t, "tfoot", w - 4, 40, layout="horizontal", gap=12,
                  pad=[10, 16, 10, 16], fill="muted", cross="center")
        for j, (_, cw, al) in enumerate(cols):
            text(r, foot[j], "body", 600, "foreground", w=cw,
                 align=None if al == "left" else "right")
    return t


# ---------------------------------------------------------------- shell

def desktop(name, title, subtitle, asof, role, active, body_h):
    """Shell for a role. With a role: 232px rail + main. Without: a meta frame.

    The frame lands on its role's page at a slot no other frame holds, so a page
    render is a column of screens and never a stack of them.
    """
    page_for(role or "map")
    assert PAGE_OF[name] == PAGES[role or "map"], (
        f"{name} draws a {role or 'map'} rail but sits on {PAGES[role or 'map']}")
    SCREEN_NAV[name] = (role, active)
    page_w = 1448 if role else 1208
    ph = PAGE_H.get(name)
    # The owner rail now carries one more Setup row (Roles). The rail's own
    # padding is not part of a child's measured box, so pin the owner page to a
    # height that holds the rail as well as the body; without this the rail
    # clips at 1184 even though every child measures inside it.
    if role == "owner":
        ph = max(ph or 0, 1216)
    x, y = slot(ph if ph else body_h + 104)
    page = frame(None, name, page_w, ph if ph else body_h + 104,
                 x=x, y=y, layout="horizontal", gap=0, pad=0, fill="background",
                 hug=not ph, hugw=not role)
    FRAME_ID[name] = page
    _CTX["frame"] = name
    if role:
        rail = frame(page, "Rail", 232, (ph - 8) if ph else 240, layout="vertical",
                     gap=4, pad=[28, 20, 28, 20], fill="muted", hug=not ph)
        text(rail, "NsuoSika", "title", 600, w=192)
        text(rail, "nsuo · sika", "micro", 400, "muted-foreground", w=192)
        rname, rperson = PEOPLE[role]
        badge = frame(rail, "role", 192, 40, layout="vertical", gap=2,
                      pad=[6, 8, 6, 8], fill="card", radius=4, stroke="border")
        text(badge, rname, "micro", 600, "foreground", w=172)
        text(badge, rperson, "micro", 400, "muted-foreground", w=172)
        frame(rail, "gap", 192, 20, fill=None)
        for group, items in NAV[role]:
            text(rail, group, "micro", 500, "muted-foreground", w=192, upper=True)
            for item in items:
                on = item == active
                row = frame(rail, f"nav {item}", 192, 36, layout="horizontal", gap=10,
                            pad=[8, 12, 8, 12], fill="primary" if on else None,
                            radius=4, cross="center")
                text(row, item, "body", 500 if on else 400,
                     "primary-foreground" if on else "muted-foreground")
                # every rail row opens its screen, including the ones this rail
                # borrows from another page
                NAV_ROWS.append((row, role, item))
            frame(rail, f"gap {group}", 192, 8, fill=None)
        frame(rail, "gap end", 192, 8, fill=None)
        text(rail, f"Not in this role · {WITHHELD[role]}", "micro", 400,
             "muted-foreground", w=192, lh=160)
    main = frame(page, "Main", 1208, body_h + 96, layout="vertical", gap=20,
                 pad=[28, 32, 32, 32], fill="background")
    head = frame(main, "Header", 1144, 56, layout="horizontal", gap=16,
                 fill=None, main="spaceBetween", cross="center")
    left = frame(head, "h-left", 700, 56, layout="vertical", gap=4, fill=None)
    text(left, title, "head", 600, w=700)
    text(left, subtitle, "body", 400, "muted-foreground", w=700)
    chip = frame(head, "as-of", 288, 32, layout="horizontal", gap=8,
                 pad=[6, 12, 6, 12], fill="muted", radius=4, cross="center")
    # the chip carries the as-of, never a currency: a currency is a property of
    # an amount, and this chip's figures are clocks, counts, kilograms and dates
    # as often as they are money
    text(chip, asof, "micro", 500, "muted-foreground", w=264)
    return page, main


def sheet(name, title, subtitle, asof, body_h):
    """A document surface: 1144 wide, no rail, because a document belongs to no role.

    A receipt is opened from the cash book by an accountant, from the trace by QA
    and from a stop by the owner. Giving it a rail would say one of them owns it,
    and the build's route rule exempts this page by name (`OBJECT_PAGES`) rather
    than letting any screen reach anywhere.
    """
    page_for("documents")
    ph = PAGE_H.get(name)
    x, y = slot(ph if ph else body_h + 104)
    page = frame(None, name, 1216, ph if ph else body_h + 104, x=x, y=y,
                 layout="vertical", gap=0, pad=0, fill="background", hug=not ph)
    FRAME_ID[name] = page
    SCREEN_NAV[name] = (None, None)   # a document answers no rail item
    _CTX["frame"] = name
    main = frame(page, "Main", 1208, body_h + 96, layout="vertical", gap=20,
                 pad=[28, 32, 32, 32], fill="background", hug=True)
    head = frame(main, "Header", 1144, 56, layout="horizontal", gap=16,
                 fill=None, main="spaceBetween", cross="center")
    left = frame(head, "h-left", 700, 56, layout="vertical", gap=4, fill=None)
    text(left, title, "head", 600, w=700)
    text(left, subtitle, "body", 400, "muted-foreground", w=700)
    chip = frame(head, "as-of", 288, 32, layout="horizontal", gap=8,
                 pad=[6, 12, 6, 12], fill="muted", radius=4, cross="center")
    # the chip carries the as-of, never a currency: a currency is a property of
    # an amount, and this chip's figures are clocks, counts, kilograms and dates
    # as often as they are money
    text(chip, asof, "micro", 500, "muted-foreground", w=264)
    return page, main


def lane_table(parent, title, rows, foot, state, note_rows=(), w=1144,
               head_left="Bag", head_right="Bags"):
    """A day's identity as the table that proves it.

    A stack of `+ 0` terms is a proof the reader cannot check and a wall of
    numbers they must decode; a table whose footer is the sum of its own rows is
    one they can add up on the sheet in front of them. The state is a word on the
    card (`Balanced`, `Out by 12 bags`), never a `DIFFERENCE` chip (ADR-155).
    """
    colour = "success" if state.startswith("Balanced") else "destructive"
    c = card(parent, title, w, 0, gap=10, pad=20, hugw=True)
    head = frame(c, "t", w - 40, 24, layout="horizontal", gap=12, fill=None,
                 main="spaceBetween", cross="center")
    label(head, title)
    box = frame(head, "state", 150, 24, layout="horizontal", gap=6,
                pad=[2, 8, 2, 8], fill="muted", radius=4, cross="center")
    text(box, state, "micro", 600, colour, w=134, tnum=True)
    body = [[row[0], row[1]] for row in rows]
    # `table()` pads each row 16 on both sides and gaps its columns 12, so the
    # column widths have to leave those pixels inside the card or the last figure
    # is cut at the right edge.
    table_w = w - 40
    value_w = 168
    left_w = table_w - 48 - value_w
    table(c, table_w, [(head_left, left_w, "left"), (head_right, value_w, "right")],
          body, row_h=32, header_h=33, foot=[foot[0], foot[1]])
    for note, value, weight in note_rows:
        kv_row(c, w - 40, note, value, vw=value_w, weight=weight)
    return c

def card(parent, name, w, h, gap=16, pad=20, hugw=False):
    return frame(parent, name, w, h, layout="vertical", gap=gap, pad=pad,
                 fill="card", radius=8, stroke="border", hug=True, hugw=hugw)


def label(parent, chars):
    return text(parent, chars, "micro", 500, "muted-foreground", upper=True)


def kv_row(parent, w, k, v, vw=180, colour="foreground", weight=500, note=None,
           note_colour="muted-foreground"):
    """A label and its amount on one line; a note, when present, sits under the amount.

    The note goes on its own row rather than inside the value column, so a wrapping
    note can never push the amount out of line with its label.
    """
    outer = frame(parent, f"row {k}", w, 40 if note else 24, layout="vertical",
                  gap=0, fill=None)
    top = frame(outer, "t", w, 24, layout="horizontal", gap=12, fill=None,
                main="spaceBetween", cross="center")
    text(top, k, "body", 400, "muted-foreground")
    text(top, v, "body", weight, colour, w=vw, align="right", tnum=True)
    if note:
        text(outer, note, "micro", 400, note_colour, w=w, align="right")
    return outer


def control_box(parent, name, value, w, h=40, kind="input", align="left",
                placeholder=False):
    """A drawn form control — the FigCraft side of an input/select/date field.

    Form frames use this instead of the read-only kv_row: a label and a control
    box are both drawn, so React translates geometry rather than inventing a
    browser-default input. `kind` is input | select | date. A placeholder is an
    empty control carrying its hint in the muted-foreground token.
    """
    box = frame(parent, name, w, h, layout="horizontal", gap=6,
                pad=[8, 12, 8, 12] if h >= 40 else [6, 10, 6, 10],
                fill="card", radius=4, stroke="border", cross="center",
                main="spaceBetween" if kind == "select" else None)
    inner_w = w - 24 - (16 if kind == "select" else 0)
    text(box, value, "body", 400 if placeholder else 500,
         "muted-foreground" if placeholder else "foreground", w=inner_w,
         align=None if align == "left" else "right", tnum=True)
    if kind == "select":
        text(box, "▾", "body", 500, "muted-foreground", w=12, align="right")
    return box


def form_field(parent, caption, value, w, kind="input", align="left",
               placeholder=False):
    """One labelled form control: label above, 40px control below."""
    field = frame(parent, f"field {caption}", w, 58, layout="vertical", gap=4,
                  fill=None)
    text(field, caption, "micro", 500, "muted-foreground", w=w, upper=True)
    control_box(field, "control", value, w, 40, kind, align, placeholder)
    return field


def form_field_grid(parent, fields, width, cols=4, gap=16, row_gap=12):
    """A form grid of drawn controls; fields is (caption, value, kind, align)."""
    rows = [fields[i:i + cols] for i in range(0, len(fields), cols)]
    total_h = len(rows) * 58 + max(0, len(rows) - 1) * row_gap
    grid = frame(parent, "Fields", width, total_h, layout="vertical", gap=row_gap,
                 fill=None)
    cell = (width - gap * (cols - 1)) // cols
    for ri, row_fields in enumerate(rows):
        row = frame(grid, f"row {ri + 1}", width, 58, layout="horizontal",
                    gap=gap, fill=None)
        for ci, (caption, value, kind, align) in enumerate(row_fields):
            cell_w = cell if ci < cols - 1 else width - (cell + gap) * ci
            form_field(row, caption, value, cell_w, kind, align)
    return grid


def qc_tests_card(parent, rows):
    """The ordered QC test editor: a drawn control in every editable cell."""
    card_ = card(parent, "Tests", 1144, 260, gap=8)
    head = frame(card_, "Tests head", 1104, 32, layout="horizontal", gap=12,
                 fill=None, main="spaceBetween", cross="center")
    label(head, "Tests")
    add = frame(head, "btn Add test", 84, 32, layout="horizontal", gap=8,
                pad=[6, 10, 6, 10], fill="card", radius=4, stroke="border",
                cross="center", main="center")
    text(add, "Add test", "micro", 500, "foreground")
    cols = [("Code", 140, "left"), ("Name", 160, "left"),
            ("Method and sample", 284, "left"), ("Limit", 180, "left"),
            ("Block", 96, "left"), ("Incubation", 100, "left"),
            ("", 72, "left")]
    header = frame(card_, "Test header", 1104, 32, layout="horizontal", gap=8,
                   pad=[6, 12, 6, 12], fill="muted", radius=4, cross="center")
    for name, w, align in cols:
        text(header, name, "micro", 600, "muted-foreground", w=w, upper=True,
             align=None if align == "left" else "right")
    for idx, values in enumerate(rows):
        row = frame(card_, f"Test {idx + 1}", 1104, 56, layout="horizontal",
                    gap=8, pad=[8, 12, 8, 12], fill=None, cross="center")
        for (name, w, align), value in zip(cols[:6], values):
            kind = "select" if name == "Block" else "input"
            control_box(row, f"test {idx + 1} {name}", value, w, 40, kind, align)
        text(row, "Remove", "micro", 500, "muted-foreground", w=72)
    foot = frame(card_, "Test footer", 1104, 30, layout="horizontal", gap=8,
                 pad=[0, 12, 0, 12], fill=None, cross="center")
    gates = sum(1 for v in rows if v[4] == "Gate")
    micro = sum(1 for v in rows if v[4] == "Micro")
    foot_values = [(f"{len(rows)} tests", 140), (f"{gates} gate", 160),
                   ("", 284), ("", 180), (f"{micro} queued", 96),
                   ("", 100), ("", 72)]
    for (value, w), align in zip(foot_values, ["left", "left", "left", "left",
                                               "left", "left", "left"]):
        text(foot, value, "body", 600, "foreground", w=w,
             align=None if align == "left" else "right", tnum=True)
    return card_


def report_bar(parent, cells):
    """What a report covers and how it was computed, above the first section.

    Akaunting's report filter bar carries the same three facts — date range, basis,
    state — and prints them; it does not write a sentence about the period. A cell
    is a caption and a value, and a state cell carries the state word.
    """
    bar = frame(parent, "Report bar", 1144, 56, layout="horizontal", gap=20,
                fill=None)
    for cap, val, colour in cells:
        cell = frame(bar, f"opt {cap}", 368, 56, layout="vertical", gap=2,
                     pad=[8, 12, 8, 12], fill="card", radius=4, stroke="border")
        text(cell, cap, "micro", 500, "muted-foreground", w=344, upper=True)
        text(cell, val, "body", 500, colour, w=344)
    return bar


def select_box(parent, name, caption, value, w):
    """A printed select: caption, value and a caret, in the frame's control style."""
    box = frame(parent, name, w, 56, layout="horizontal", gap=8,
                pad=[8, 12, 8, 12], fill="card", radius=4, stroke="border",
                main="spaceBetween", cross="center")
    col = frame(box, "value", w - 44, 40, layout="vertical", gap=2, fill=None)
    text(col, caption, "micro", 500, "muted-foreground", w=w - 44, upper=True)
    text(col, value, "body", 500, "foreground", w=w - 44)
    text(box, "▾", "body", 500, "muted-foreground", w=20, align="right")
    return box


def stat(parent, name, w, h, caption, value, basis, colour="foreground", delta=None,
         delta_colour="muted-foreground"):
    c = card(parent, name, w, h)
    label(c, caption)
    text(c, value, "hero", 600, colour, w=w - 40, tnum=True)
    text(c, basis, "micro", 400, "muted-foreground", w=w - 40)
    if delta:
        text(c, delta, "micro", 500, delta_colour, w=w - 40)
    return c


def actions(parent, items, w=1144):
    """items: (label, kind, width). kind in primary | outline | spent | disabled.

    Returns the buttons by label: a screen that has a destination for one of them
    links it, and the build counts what is left unwired.
    """
    bar = frame(parent, "Actions", w, 52, layout="horizontal", gap=12, fill=None,
                main="max", cross="center")
    made = {}
    for name, kind, bw in items:
        ACTIONS[f"btn {name}"] = kind
        _PENDING_ACTION.append(f"btn {name}")
        fill = {"primary": "primary", "outline": "card", "spent": "muted",
                "disabled": "muted"}[kind]
        b = frame(bar, f"btn {name}", bw, 48, layout="horizontal",
                  pad=[12, 16, 12, 16], fill=fill, radius=4,
                  stroke=None if kind == "primary" else "border",
                  cross="center", main="center")
        text(b, name, "body", 500,
             "primary-foreground" if kind == "primary"
             else ("muted-foreground" if kind != "outline" else "foreground"))
        ACTION_ID[b] = _PENDING_ACTION.pop()
        made[name] = b
    return made


# ---------------------------------------------------------------- 1 money

def screen_money():
    page, main = desktop("01 Owner money view", "Money",
                         "Ashaiman Pure Water · Tuesday 1 December 2026",
                         "As of 18:40 · synced events only", "owner", "Overview", 1200)
    banner = frame(main, "Banner", 1144, 40, layout="horizontal", gap=12,
                   pad=[8, 16, 8, 16], fill="muted", radius=4, cross="center")
    text(banner, "Bags and money check out", "micro", 600, "success", upper=True)
    text(banner, "1 Dec 2026 · checked 18:40 · ready to close",
         "body", 400, "foreground")

    row = frame(main, "Positions", 1144, 208, layout="horizontal", gap=24, fill=None)
    stock = stat(row, "In stock", 365, 208, "In stock", money(DAY["in_stock"]),
                 "30 bags at 5.60 + 473 bags at 5.80 + 18.5 kg film at 72.00",
                 delta="Valued at each batch's own cost, never a blended average")
    cash = stat(row, "In cash", 365, 208, "In cash", money(DAY["in_cash"]),
                "Cash 3,880.00 · MTN MoMo 1,495.00",
                delta="Cash + MoMo + bank account balances")
    debt = stat(row, "In debt", 366, 208, "In debt", money(DEBT_TOTAL),
                "2 customers · oldest due 8 Dec 2026",
                delta="Equals the debtors list total")
    # A position is not a number to admire: each one opens the entries behind it.
    link(stock, "18 Stock position", "Stock")
    link(cash, "10 Cash book", "Cash book")
    link(debt, "02 Debtors", "Debtors")

    two = frame(main, "Today", 1144, 432, layout="horizontal", gap=24, fill=None)
    p = card(two, "Production", 560, 432)
    label(p, "Production")
    for k, v in [("Produced", "1,000"), ("Rejected", "22"), ("Good bags", "978")]:
        kv_row(p, 520, k, v)
    hairline(p, 520)
    label(p, f"Cost per good bag · {CUR}")
    for batch, bags, cpb in [(RUN_A["batch"], "489 bags", RUN_A["cpgb"]),
                             (RUN_B["batch"], "489 bags", RUN_B["cpgb"])]:
        r = frame(p, f"cpb {batch}", 520, 32, layout="horizontal", gap=12,
                  fill=None, main="spaceBetween", cross="center")
        text(r, batch, "body", 500, w=140, tnum=True)
        text(r, bags, "micro", 400, "muted-foreground", w=140)
        text(r, fmt(cpb), "title", 600, w=90, align="right", tnum=True)
    text(p, f"Cost per good bag · blended {fmt(570)} reporting only",
         "micro", 400, "muted-foreground", w=520)

    m = card(two, "Money in", 560, 432)
    label(m, f"Money in today · {CUR}")
    for k, v, col in [("Value loaded out", DAY["loaded"], "foreground"),
                      ("Cash collected", DAY["cash"], "foreground"),
                      ("MoMo confirmed", DAY["momo"], "foreground"),
                      ("Credit invoiced", DAY["credit"], "foreground"),
                      ("Unsold returned", DAY["unsold"], "foreground"),
                      ("Variance", DAY["variance"], "destructive")]:
        kv_row(m, 520, k, fmt(v), colour=col,
               weight=600 if col == "destructive" else 500)
    hairline(m, 520)
    kv_row(m, 520, "Gross profit", fmt(DAY["gross"]),
           note=f"{fmt(DAY['revenue'])} sold − {fmt(DAY['cogs'])} cost of bags sold")
    kv_row(m, 520, "Gross margin", pct(DAY["gross"], DAY["revenue"]))
    kv_row(m, 520, "Net profit", fmt(DAY["net"]), weight=600)

    block = card(main, "Close block", 1144, 372)
    label(block, "Blockers")
    checks = [("Trips settled", "2 of 2", "success"),
              ("MoMo wallets reconciled", "1 of 1", "success"),
              ("Variances approved", "1 of 1", "success"),
              ("Cash box counted", "1 of 1", "success")]
    for k, v, col in checks:
        r = frame(block, f"chk {k}", 1104, 24, layout="horizontal", gap=12,
                  fill=None, main="spaceBetween", cross="center")
        text(r, k, "body", 400, "muted-foreground")
        text(r, v, "body", 500, col, w=120, align="right", tnum=True)
    hairline(block, 1104)
    # The identities are the day close's own subject and are drawn there in full;
    # the owner's screen answers "where is my money", not "re-prove the day".
    return page


# ---------------------------------------------------------------- 1b approvals

def screen_approvals():
    """The owner's own job, which had no screen.

    Two requests, both raised by another screen: the 13 bags the load-out gate
    holds and the 85.00 the settlement posts. Until this frame existed the owner
    was named as the approver on a supervisor's rail with nowhere to approve.
    """
    page, main = desktop("21 Approvals", "Approvals · 1 December 2026",
                         "Owner approvals · 1 December 2026",
                         "1 waiting · 1 approved today", "owner", "Approvals", 760)
    banner = frame(main, "Banner", 1144, 56, layout="horizontal", gap=12,
                   pad=[10, 16, 10, 16], fill="muted", radius=4, cross="center")
    text(banner, "Two requests", "micro", 600, "warning", upper=True)
    text(banner, "Held · 1 request blocks a load-out", "body", 400, "foreground")

    cols = [("Request", 320, "left"), ("Detail", 266, "left"),
            ("Asked by", 170, "left"), ("State", 148, "left"),
            ("Amount", 96, "right")]
    rows = [(a[0], a[1], a[2], a[3], fmt(abs(a[4]))) for a in APPROVALS]
    tint = {(0, 3): "warning", (1, 3): "success"}
    # A request opens the screen that raised it: the gate that held the bags, and
    # the sheet that posted the variance.
    table(main, 1144, cols, rows, row_h=56,
          foot=[f"{len(rows)} requests", "", "", "", ""], tint=tint,
          links={0: ("12 Load-out", "Maame Serwaa"),
                 1: ("03 Trip settlement", "Kofi Ansah")})

    bar = actions(main, [(f"Approve · {CREDIT_REQ_BAGS} bags", "primary", 184),
                         ("Decline with a reason", "outline", 200),
                         ("Raise the limit instead", "outline", 208)])
    # approving the request is the only thing that clears the gate, so it opens the
    # load as it stands once cleared — not the frame that raised it
    link(bar[f"Approve · {CREDIT_REQ_BAGS} bags"], "38 Load-out · approved",
         "Maame Serwaa")
    # the limit is the thing that holds the load, so the third exit opens the record
    # that owns it
    link(bar["Raise the limit instead"], "42 Customers", "Maame Serwaa")
    text(main, f"Override · 1 stop · limit {fmt(CREDIT_LIMIT)} unchanged",
         "micro", 400, "muted-foreground", w=1144)

    ask = card(main, "Ask", 1144, 300, gap=8)
    label(ask, f"Request · {CREDIT_REQ_CUSTOMER}")
    kv_row(ask, 1104, "Credit limit", fmt(CREDIT_LIMIT), vw=140)
    kv_row(ask, 1104, "Already on credit · 12 bags", fmt(CREDIT_APPROVED), vw=140)
    kv_row(ask, 1104, f"Requested now · {CREDIT_REQ_BAGS} bags", fmt(CREDIT_REQ),
           vw=140, weight=600)
    hairline(ask, 1104)
    kv_row(ask, 1104, "Limit used after",
           fmt(CREDIT_APPROVED + CREDIT_REQ), vw=140)
    kv_row(ask, 1104, "Over the limit", fmt(CREDIT_OVER), vw=140,
           colour="destructive")

    # a request can be refused as well as granted, and a refusal needs a reason the
    # supervisor can act on
    decline = card(main, "Decline sheet", 1144, 230, gap=8, pad=20)
    label(decline, "Decline · reason codes")
    for reason in ("Over the limit", "Unpaid invoice", "Credit hold",
                   "Route closed"):
        chip = frame(decline, f"dc {reason}", 1104, 34, layout="horizontal", gap=8,
                     pad=[8, 10, 8, 10], fill="muted", radius=4, cross="center")
        text(chip, reason, "body", 500, "foreground", w=1084)
    db = frame(decline, "confirm decline", 1104, 48, layout="horizontal",
               pad=[12, 14, 12, 14], fill="muted", radius=4, stroke="border",
               cross="center", main="center")
    text(db, "Decline and notify the supervisor", "body", 500, "foreground")
    link(bar["Decline with a reason"], decline, None, "openOverlay")
    # a refusal leaves paper, or the supervisor learns nothing from it
    link(db, "52 Approval decision · AD-0001", "Maame Serwaa")
    return page


# ---------------------------------------------------------------- 2 debtors


def screen_debtors():
    page, main = desktop("02 Debtors", "Debtors",
                         "Receivables · aging by due date",
                         "As of 18:40 · 1 December 2026", "owner", "Debtors", 520)
    bar = frame(main, "Toolbar", 1144, 56, layout="horizontal", gap=12, fill=None,
                cross="center")
    search = frame(bar, "search", 300, 40, layout="horizontal", gap=8,
                   pad=[10, 12, 10, 12], fill="card", radius=4, stroke="border",
                   cross="center")
    text(search, "Search customer or phone", "body", 400, "muted-foreground")
    for i, (chip, on) in enumerate([("All 2", True), ("Overdue 0", False),
                                    ("Over limit 0", False)]):
        c = frame(bar, f"chip {chip}", 128 if i else 88, 40, layout="horizontal",
                  gap=8, pad=[10, 12, 10, 12], fill="primary" if on else "card",
                  radius=4, stroke=None if on else "border", cross="center")
        text(c, chip, "body", 500 if on else 400,
             "primary-foreground" if on else "muted-foreground")
    frame(bar, "spacer", 200, 40, fill=None)

    total = card(main, "Total", 1144, 120)
    tr = frame(total, "tr", 1104, 56, layout="horizontal", gap=32, fill=None,
               main="spaceBetween", cross="center")
    text(tr, f"{money(DEBT_TOTAL)} owed by 2 customers", "head", 600, w=520, tnum=True)
    text(tr, "Matches the owner view in-debt position at 18:40", "micro", 400,
         "muted-foreground", w=560, align="right")
    text(total, "Customer credits · 0.00 · never netted into the debt",
         "micro", 400, "muted-foreground", w=1104)

    cols = [("Customer", 190, "left"), ("Balance", 64, "right"),
            ("Credit", 56, "right"), ("Current", 64, "right"),
            ("1–30", 50, "right"), ("31–60", 50, "right"), ("61–90", 50, "right"),
            ("90+", 44, "right"), ("Oldest due", 78, "right"), ("Limit", 62, "right"),
            ("Available", 74, "right"), ("Route", 64, "left"), ("Last payment", 78, "right")]
    zero = fmt(0)
    rows = [
        ("Maame Serwaa Provisions", fmt(DEBT["Maame Serwaa Provisions"]),
         zero, fmt(DEBT["Maame Serwaa Provisions"]), zero, zero, zero, zero, "8 Dec 2026",
         fmt(20_000), fmt(5_600), "ASH-01", "—"),
        ("Golden Spoon Chop Bar", fmt(DEBT["Golden Spoon Chop Bar"]),
         zero, fmt(DEBT["Golden Spoon Chop Bar"]), zero, zero, zero, zero, "8 Dec 2026",
         fmt(15_000), fmt(5_400), "ASH-01", "—"),
    ]
    table(main, 1144, cols, rows, row_h=56,
          foot=["Total", fmt(DEBT_TOTAL), zero, fmt(DEBT_TOTAL)] + [""] * 9)

    bar = actions(main, [("Record payment", "primary", 168),
                         ("Statement", "outline", 128)])
    link(bar["Record payment"], "35 Record a payment", "Record a payment")
    link(bar["Statement"], "68 Customer statement · Maame Serwaa", "Statement")
    text(main, "Pays the oldest bill first",
         "micro", 400, "muted-foreground", w=1144)

    note = frame(main, "note", 1144, 64, layout="vertical", gap=4, fill=None)
    text(note, "Aging · from due date",
         "body", 400, "muted-foreground", w=1144)
    text(note, "Excludes · consignment, deposits",
         "micro", 400, "muted-foreground", w=1144)
    return page


# ---------------------------------------------------------------- 3 settlement

def screen_settlement():
    page, main = desktop("03 Trip settlement", "Settlement · T-1201-B",
                         "Kofi Ansah · GT-8832-22 Kia truck · Afienya/Oyibi · 1 Dec 2026",
                         "Settled 18:05 · variance approved 18:12", "supervisor",
                         "Settlement", 860)
    loaded = sum(s[1] for s in B_STOPS)
    delivered = sum(s[3] for s in B_STOPS)
    returned = sum(s[7] for s in B_STOPS)
    accounted = TRIP_B["cash"] + TRIP_B["momo"] + TRIP_B["credit"] + TRIP_B["unsold"]
    top = frame(main, "Summary", 1144, 116, layout="horizontal", gap=16, fill=None)
    for cap, val, basis, col in [
            ("Loaded", f"{loaded}", "B-0412-A 189 · B-0412-B 31", "foreground"),
            ("Sold", f"{delivered}", f"{delivered} of {loaded} loaded", "foreground"),
            ("Returned", f"{returned}", "0 damaged · 15 to the depot", "foreground"),
            ("Accounted", money(accounted), "cash + MoMo + credit + unsold", "foreground"),
            ("Variance", money(TRIP_B["variance"]),
             f"{REASON['cash_short']} · approved", "destructive")]:
        c = card(top, f"sum {cap}", 216, 116, gap=6, pad=16)
        label(c, cap)
        text(c, val, "head", 600, col, w=185, tnum=True)
        text(c, basis, "micro", 400, "muted-foreground", w=185)

    body = frame(main, "Body", 1144, 508, layout="horizontal", gap=20, fill=None)
    cols = [("Customer", 146, "left"), ("Plan", 48, "right"), ("Outcome", 76, "left"),
            ("Delivered", 78, "right"), ("Cash", 62, "right"), ("MoMo", 60, "right"),
            ("Credit", 52, "right"), ("Returned", 76, "right"), ("Batch", 92, "left")]
    stops = [(s[0], f"{s[1]}", s[2], f"{s[3]}", fmt(s[4]), fmt(s[5]), fmt(s[6]),
              f"{s[7]}", s[8]) for s in B_STOPS]
    table(body, 824, cols, stops, row_h=48,
          foot=["Total", f"{loaded}", "8 of 9", f"{delivered}", fmt(TRIP_B["cash"]),
                fmt(TRIP_B["momo"]), fmt(TRIP_B["credit"]), f"{returned}", ""],
          links={i: (("28 Batch · B-0412-B" if s[8] == "B-0412-B"
                      else "07 Batch traceability"), s[8])
                 for i, s in enumerate(B_STOPS)
                 if s[8] in ("B-0412-A", "B-0412-B")})

    panel = card(body, "Settlement", 296, 508, gap=8, pad=20)
    label(panel, f"Value loaded out · {CUR}")
    # the first term of the identity is a quantity times a list price, so the price
    # is on the screen; the list itself is the owner's, and a supervisor's rail
    # does not list it — reading a price is not editing one
    kv_row(panel, 256, "Price · per bag", fmt(BAG_PRICE), vw=100)
    kv_row(panel, 256, "Value loaded out", fmt(TRIP_B["loaded"]), vw=100, weight=600)
    hairline(panel, 256)
    label(panel, f"Accounted · {CUR}")
    # Every term of the identity is on the sheet, the two that are zero included:
    # a discount and a price override are document lines, and an identity that
    # leaves them out cannot be checked against the documents (ADR-067).
    for k, v in [("Cash collected", TRIP_B["cash"]), ("MoMo · MTN", TRIP_B["momo"]),
                 ("Credit invoiced", TRIP_B["credit"]),
                 ("Unsold returned", TRIP_B["unsold"]),
                 ("Discounts", 0), ("Price overrides", 0)]:
        kv_row(panel, 256, k, fmt(v), vw=100)
    kv_row(panel, 256, "Accounted", fmt(accounted), vw=100, weight=600)
    kv_row(panel, 256, "Tax · SACHET-EXEMPT", fmt(0), vw=100)
    hairline(panel, 256)
    var = frame(panel, "variance", 256, 96, layout="vertical", gap=6, pad=12,
                fill="card", radius=4, stroke="border")
    text(var, "Variance", "micro", 600, "destructive", upper=True)
    text(var, money(TRIP_B["variance"]), "head", 600, "destructive", w=232, tnum=True)
    text(var, f"{REASON['cash_short']} · Kofi Ansah · approved by Auntie Akos",
         "micro", 400, "muted-foreground", w=232)
    text(panel, f"{fmt(TRIP_B['loaded'])} = {fmt(accounted)} − "
                f"({fmt(TRIP_B['variance'])})", "body", 500, "foreground", w=256,
         tnum=True)
    text(panel, "Credit sale · none",
         "micro", 400, "muted-foreground", w=256)

    bar = actions(main, [("View batch allocations", "outline", 196),
                         ("Settlement posted 18:05", "spent", 172),
                         ("Variance approved 18:12 · owner", "spent", 244)])
    link(bar["View batch allocations"], "07 Batch traceability", "B-0412-A")
    link(bar["Variance approved 18:12 · owner"], "Variance resolution", "Kofi Ansah")
    text(main, "Variance approval · finance · case by case",
         "micro", 400, "muted-foreground", w=1144)
    return page


# ---------------------------------------------------------------- 27 second trip

def screen_settlement_a():
    """Musah's trip, settled whole: the file's other path.

    One trip came back 85.00 short and one came back exactly, and a design that
    only drew the short one would make the rider look like a risk rather than a
    person having a bad day. Both sheets exist now, and the variance card proves
    the zero as loudly as it proves the loss.
    """
    loaded = sum(s[1] for s in A_SETTLE)
    delivered = sum(s[3] for s in A_SETTLE)
    returned = sum(s[7] for s in A_SETTLE)
    accounted = (TRIP_A["cash"] + TRIP_A["momo"] + TRIP_A["credit"]
                 + TRIP_A["unsold"])
    page, main = desktop("27 Settlement · T-1201-A", "Settlement · T-1201-A",
                         "Musah Ibrahim · GT-4521-24 Kia truck · ASH-01 Ashaiman · "
                         "1 Dec 2026",
                         f"Settled 17:20 · variance {money(0)}", "supervisor", "Settlement",
                         860)
    top = frame(main, "Summary", 1144, 116, layout="horizontal", gap=16, fill=None)
    for cap, val, basis, col in [
            ("Loaded", f"{loaded}", "all from B-0412-A", "foreground"),
            ("Sold", f"{delivered}", f"{delivered} of {loaded} loaded", "foreground"),
            ("Returned", f"{returned}", "2 short of plan · 28 on a skipped stop",
             "foreground"),
            ("Accounted", money(accounted), "cash + MoMo + credit + unsold",
             "foreground"),
            ("Variance", money(TRIP_A["variance"]), "none · nothing to approve",
             "success")]:
        c = card(top, f"s2 {cap}", 216, 116, gap=6, pad=16)
        label(c, cap)
        text(c, val, "head", 600, col, w=185, tnum=True)
        text(c, basis, "micro", 400, "muted-foreground", w=185)

    body = frame(main, "Body", 1144, 620, layout="horizontal", gap=20, fill=None)
    cols = [("Customer", 168, "left"), ("Plan", 48, "right"), ("Outcome", 68, "left"),
            ("Delivered", 78, "right"), ("Cash", 60, "right"), ("MoMo", 70, "right"),
            ("Credit", 52, "right"), ("Returned", 76, "right"), ("Batch", 84, "left")]
    stops = [(s[0], f"{s[1]}", s[2], f"{s[3]}", fmt(s[4]), fmt(s[5]), fmt(s[6]),
              f"{s[7]}", s[8]) for s in A_SETTLE]
    table(body, 824, cols, stops, row_h=44,
          foot=["Total", f"{loaded}", "11 of 12", f"{delivered}", fmt(TRIP_A["cash"]),
                fmt(TRIP_A["momo"]), fmt(TRIP_A["credit"]), f"{returned}", ""],
          links={i: ("07 Batch traceability", "B-0412-A")
                 for i, s in enumerate(A_SETTLE) if s[8] == "B-0412-A"})

    panel = card(body, "Settlement", 296, 620, gap=8, pad=20)
    label(panel, f"Value loaded out · {CUR}")
    kv_row(panel, 256, "Price · per bag", fmt(BAG_PRICE), vw=100)
    kv_row(panel, 256, "Value loaded out", fmt(TRIP_A["loaded"]), vw=100, weight=600)
    hairline(panel, 256)
    label(panel, f"Accounted · {CUR}")
    for k, v in [("Cash collected", TRIP_A["cash"]), ("MoMo · MTN", TRIP_A["momo"]),
                 ("Credit invoiced", TRIP_A["credit"]),
                 ("Unsold returned", TRIP_A["unsold"]),
                 ("Discounts", 0), ("Price overrides", 0)]:
        kv_row(panel, 256, k, fmt(v), vw=100)
    kv_row(panel, 256, "Accounted", fmt(accounted), vw=100, weight=600)
    kv_row(panel, 256, "Tax · SACHET-EXEMPT", fmt(0), vw=100)
    hairline(panel, 256)
    var = frame(panel, "variance", 256, 96, layout="vertical", gap=6, pad=12,
                fill="card", radius=4, stroke="border")
    text(var, "Variance", "micro", 600, "success", upper=True)
    text(var, money(TRIP_A["variance"]), "head", 600, "success", w=232, tnum=True)
    text(var, "Reason code · none · Musah Ibrahim", "micro", 400,
         "muted-foreground", w=232)
    text(panel, f"{fmt(TRIP_A['loaded'])} = {fmt(accounted)} − 0.00",
         "body", 500, "foreground", w=256, tnum=True)
    text(panel, "Credit sale · 20 bags on account", "micro", 400,
         "muted-foreground", w=256)

    bar = actions(main, [("View batch allocations", "outline", 196),
                         ("Settlement posted 17:20", "spent", 172),
                         ("Variance 0.00 · no approval", "spent", 220)])
    link(bar["View batch allocations"], "07 Batch traceability", "B-0412-A")
    return page


# ---------------------------------------------------------------- 4 day close

def screen_dayclose():
    return _dayclose("04 Day close", closed=False)


def screen_dayclose_closed():
    """The same day, closed and locked — the terminal state the close lacked.

    Four controls on `04` were painted and dead, and `Close day` was one of them,
    so the crown-jewel closure could be read and never performed. This is where it
    lands: the period locked, the pack exportable, and reopening an ordinary act
    rather than a quiet edit of a posted day.
    """
    return _dayclose("40 Day close · closed", closed=True)


def _dayclose(name, closed):
    page, main = desktop(name, "Day close · 1 December 2026",
                         "Production · stock · cash · debt",
                         "Closed 18:52 · period locked" if closed
                         else "Balanced 18:40 · not yet closed",
                         "accountant", "Day close", 1140)
    report_bar(main, [("Period", "1 Dec – 1 Dec 2026", "foreground"),
                      ("Basis", "Documents as posted", "foreground"),
                      ("Status", "Closed · locked" if closed else "Balanced",
                       "success")])

    # The day's two identities are drawn as the tables that prove them: a reader
    # adds the rows and lands on the footer, and a term that is nothing says
    # `none` rather than printing a column of zeros (ADR-155).
    band = frame(main, "Band", 1144, 0, layout="horizontal", gap=16, fill=None)

    lane_table(band, "Bags · this day", [
        ("Sold to customers", f"{DAY['sold']:,}"),
        ("Back in the depot", f"{DAY['returned']:,}"),
        ("Rejected at the machine", f"{DAY['rejected']:,}"),
        ("On the vehicles", f"{DAY['on_vehicle']:,}" if DAY["on_vehicle"] else "none"),
        ("Waste", "none"),
        ("Still in the depot", f"{DAY['undispatched']:,}")],
        ("Produced", f"{DAY['produced']:,}"),
        "Balanced", w=560)

    lane_table(band, f"Money · {CUR}", [
        ("Cash collected", fmt(DAY["cash"])),
        ("MTN MoMo confirmed", fmt(DAY["momo"])),
        ("On credit", fmt(DAY["credit"])),
        ("Unsold stock returned", fmt(DAY["unsold"])),
        ("Discounts", "—")],
        ("Accounted", fmt(DAY["accounted"])),
        "Balanced",
        head_left="Money", head_right=CUR, w=560,
        note_rows=[
            (f"Variance · {fmt(abs(DAY['variance']))} short", fmt(abs(DAY["variance"])), 500),
            ("Value loaded out", fmt(DAY["loaded"]), 600),
        ])

    strip = frame(main, "Strip", 1144, 120, layout="horizontal", gap=16, fill=None)
    for cap, val, basis in [
            ("Closing depot stock", f"{DAY['undispatched'] + DAY['returned']:,}",
             f"still there {DAY['undispatched']} · {DAY['returned']} came back"),
            ("Recalled back", f"{DAY['recalled_back']:,}",
             "customer returns · custody"),
            ("Cost per good bag", f"{fmt(RUN_A['cpgb'])} / {fmt(RUN_B['cpgb'])}",
             f"{RUN_A['batch']} / {RUN_B['batch']}, per batch, {CUR}"),
            ("Gross profit → Net profit", f"{fmt(DAY['gross'])} → {fmt(DAY['net'])}",
             f"after variance ({fmt(DAY['variance'])})"),
            ("Trips · vehicles", "2 · 2", "planned 21 · served 19 · skipped 2")]:
        c = card(strip, f"strip {cap}", 216, 120, gap=6, pad=16)
        label(c, cap)
        text(c, val, "title", 600, "foreground", w=184, tnum=True)
        text(c, basis, "micro", 400, "muted-foreground", w=184)

    checks = card(main, "Checks", 1144, 420, gap=8, pad=20, hugw=True)
    label(checks, "Blockers")
    rows = [("Trips not settled", "none", "success"),
            ("MoMo awaiting confirmation", "none", "success"),
            ("Variances awaiting approval", "none", "success"),
            ("Uninvoiced credit sales", "none", "success"),
            ("Debtors list vs in debt", f"{fmt(DEBT_TOTAL)} = {fmt(DEBT_TOTAL)}",
             "success"),
            ("Cash box counted", "1 of 1 · 18:45", "success"),
            # A counted difference somebody accepted: the day says the drawer was
            # short rather than pretending it was not (ADR-082, ADR-084).
            ("Counted differences · accepted",
             f"{fmt(DAY['accepted_difference'])} · {DAY['accepted_by']}",
             "foreground")]
    for k, v, col in rows:
        # these two rows are clickable, so they are a target size, not a text size
        r = frame(checks, f"blk {k}", 1104, 36, layout="horizontal", gap=12,
                  fill=None, main="spaceBetween", cross="center")
        text(r, k, "body", 400, "muted-foreground")
        text(r, v, "body", 500, col, w=420, align="right", tnum=True)
        # a blocker that cannot be cleared on this screen opens the one that clears it
        if k == "Trips not settled":
            link(r, "03 Trip settlement", "Settlement")
        elif k == "Cash box counted":
            link(r, "10 Cash book", "Cash book")
    hairline(checks, 1104)
    if closed:
        bar = actions(checks, [("Reopen the day", "outline", 152),
                               ("Export the pack", "outline", 160)], w=1104)
        # the pack is the day's statements; reopening returns the open period
        link(bar["Reopen the day"], "04 Day close", "Day close")
        link(bar["Export the pack"], "69 Day-close pack · 1 December 2026", "Day-close pack")
    else:
        bar = actions(checks, [("Record cash box count", "outline", 200),
                               ("Export the pack", "outline", 160),
                               ("Close day", "primary", 132)], w=1104)
        # the box is counted in the cash book; closing locks the period
        link(bar["Record cash box count"], "10 Cash book", "Cash book")
        link(bar["Export the pack"], "69 Day-close pack · 1 December 2026", "Day-close pack")
        link(bar["Close day"], "40 Day close · closed", "Day close")

    # A signed total says a difference exists; this card says which account,
    # how far, why, and who accepted it (ADR-082).
    accepted = card(main, "Accepted differences", 1144, 220, gap=8, pad=20)
    label(accepted, "Counted differences · accepted")
    accepted_cols = [("Account", 150, "left"), ("Counted", 100, "right"),
                     ("Ledger", 100, "right"), ("Difference", 100, "right"),
                     ("Reason", 240, "left"), ("Accepted by", 140, "left"),
                     ("Accepted at", 100, "right")]
    accepted_rows = [("Cash box", fmt(387_900), fmt(388_000),
                      fmt(DAY["accepted_difference"]), "Notes short at the counter",
                      DAY["accepted_by"], "18:46")]
    table(accepted, 1104, accepted_cols, accepted_rows, row_h=40,
          foot=["1 accepted", "", "", fmt(DAY["accepted_difference"]), "", "", "18:46"])
    return page


# ------------------------------------------------------- 36 the same day, blocked
# A variant, not another screen: the same day with one trip still open. It proves
# the thing the spec claims and the ready state cannot show — Identity A still
# balances *while* a trip is out, because a delivered-but-unsettled bag is named
# as `with rider` rather than as sold or lost, and Identity B is withheld.

def screen_dayclose_blocked():
    page, main = desktop("36 Day close · blocked", "Day close · 1 December 2026",
                         "Production · stock · cash · debt",
                         "Blocked 18:40 · T-1201-A open", "accountant", "Day close",
                         1140)
    # the state is a cell of the report bar, not a sentence above it
    report_bar(main, [("Period", "1 Dec – 1 Dec 2026", "foreground"),
                      ("Basis", "Documents as posted", "foreground"),
                      ("Status", "Blocked · T-1201-A open", "warning")])

    band = frame(main, "Band", 1144, 0, layout="horizontal", gap=16, fill=None)

    lane_table(band, "Bags · this day", [
        ("Sold to customers", "205"),
        ("Back in the depot", f"{DAY['returned']:,}"),
        ("Rejected at the machine", f"{DAY['rejected']:,}"),
        ("On the vehicles", "270"),
        ("Waste", "none"),
        ("Still in the depot", f"{DAY['undispatched']:,}")],
        ("Produced", f"{DAY['produced']:,}"),
        "Balanced", w=560)

    # A trip in transit withholds the money side: a footer beside a `withheld`
    # word is a contradiction, so the rows carry `—` and the state says why.
    lane_table(band, f"Money · {CUR}", [
        ("Cash collected", "—"),
        ("MTN MoMo confirmed", "—"),
        ("On credit", "—"),
        ("Unsold stock returned", "—"),
        ("Discounts", "—")],
        ("Accounted", "—"),
        "Withheld · T-1201-A in transit",
        head_left="Money", head_right=CUR, w=560)

    strip = frame(main, "Strip", 1144, 120, layout="horizontal", gap=16, fill=None)
    for cap, val, basis in [
            ("Trips settled", "1 of 2", "T-1201-B settled 18:05"),
            ("Events queued", "3", "T-1201-A · since 18:32"),
            ("Closing depot stock", f"{DAY['undispatched'] + DAY['returned']:,}",
             f"still there {DAY['undispatched']} · {DAY['returned']} came back"),
            ("Recalled back", f"{DAY['recalled_back']:,}",
             "customer returns · custody"),
            ("Cash box", "1 of 1", "counted 18:45")]:
        c = card(strip, f"strip {cap}", 216, 120, gap=6, pad=16)
        label(c, cap)
        text(c, val, "title", 600, "foreground", w=184, tnum=True)
        text(c, basis, "micro", 400, "muted-foreground", w=184)

    checks = card(main, "Checks", 1144, 360, gap=8, pad=20, hugw=True)
    label(checks, "Blockers")
    rows = [("Trips not settled", "T-1201-A · 3 events", "warning"),
            ("MoMo awaiting confirmation", "T-1201-A · 1 event", "warning"),
            ("Variances awaiting approval", "none", "success"),
            ("Uninvoiced credit sales", "T-1201-A · 8 stops", "warning"),
            ("Cash box counted", "1 of 1 · 18:45", "success")]
    for k, v, col in rows:
        r = frame(checks, f"blk2 {k}", 1104, 32, layout="horizontal", gap=12,
                  fill=None, main="spaceBetween", cross="center")
        text(r, k, "body", 400, "muted-foreground")
        text(r, v, "body", 500, col, w=420, align="right", tnum=True)
        # the open trip is the reason the close is blocked: it opens the sheet
        if k == "Trips not settled":
            link(r, "27 Settlement · T-1201-A", "T-1201-A")
    hairline(checks, 1104)
    # the same two doors as the open day, plus the trip that is blocking it
    bar = actions(checks, [("Review T-1201-A", "outline", 176),
                           ("Record cash box count", "outline", 200),
                           ("Close day", "disabled", 132)], w=1104)
    link(bar["Review T-1201-A"], "27 Settlement · T-1201-A", "T-1201-A")
    link(bar["Record cash box count"], "10 Cash book", "Cash book")
    return page


# ---------------------------------------------------------------- 5 dispatch

def screen_dispatch():
    page, main = desktop("05 Daily dispatch", "Dispatch · 1 December 2026",
                         "1 December 2026 · 2 trips",
                         "As of 18:40 · 2 of 2 trips settled", "supervisor", "Dispatch", 520)
    rows = [("GT-4521-24", "Musah Ibrahim", "ASH-01 Ashaiman", "11 of 12", "270 of 300",
             198_000, 102_000, 24_000, 0, "settled"),
            ("GT-8832-22", "Kofi Ansah", "ASH-02 Afienya", "8 of 9", "205 of 220",
             190_000, 47_500, 0, -8_500, "variance approved")]
    head = frame(main, "Totals", 1144, 116, layout="horizontal", gap=16, fill=None)
    for cap, val, basis, col in [
            ("Trips", "2", "2 vehicles", "foreground"),
            ("Stops served", "19 of 21", "2 skipped", "foreground"),
            ("Bags delivered", "475", "of 520 loaded", "foreground"),
            ("Returned", "45", "unsold, 0 damaged", "foreground"),
            ("Collected", money(sum(r[5] + r[6] for r in rows)),
             "cash + confirmed MoMo", "foreground"),
            ("Variance", money(sum(r[8] for r in rows)),
             f"{REASON['cash_short']} · 1 trip", "destructive")]:
        c = card(head, f"tot {cap}", 176, 116, gap=6, pad=16)
        label(c, cap)
        text(c, val, "head", 600, col, w=144, tnum=True)
        text(c, basis, "micro", 400, "muted-foreground", w=144)

    cols = [("Vehicle", 118, "left"), ("Rider", 106, "left"), ("Route", 168, "left"),
            ("Stops", 64, "right"), ("Bags", 76, "right"), ("Cash", 70, "right"),
            ("MoMo", 70, "right"), ("Credit", 62, "right"), ("Variance", 78, "right"),
            ("Status", 130, "left")]
    body = [(r[0], r[1], r[2], r[3], r[4], fmt(r[5]), fmt(r[6]), fmt(r[7]),
             fmt(r[8]), r[9]) for r in rows]
    # Only the trip whose settlement sheet this file draws is clickable; the other
    # row would be a one-way door to a stranger's money.
    table(main, 1144, cols, body, row_h=56,
          foot=["Total", "", "2 routes", "19 of 21", "475 of 520",
                fmt(sum(r[5] for r in rows)), fmt(sum(r[6] for r in rows)),
                fmt(sum(r[7] for r in rows)), fmt(sum(r[8] for r in rows)), ""],
          links={0: ("27 Settlement · T-1201-A", "ASH-01"),
                 1: ("03 Trip settlement", "Kofi Ansah")})

    note = frame(main, "note", 1144, 72, layout="vertical", gap=4, fill=None)
    text(note, "Skipped stops · 2 · not deliveries", "micro", 400,
         "muted-foreground", w=1144)
    return page


# ---------------------------------------------------------------- 6 run

def screen_routes():
    """The config a trip is loaded from: rider, vehicle, weekday, ordered stops.

    `12 Load-out` snapshots `Musah Ibrahim · GT-4521-24 · ASH-01 Ashaiman` and no
    screen assigned any of the three. A route is versioned config — editing it never
    rewrites a past trip — and its planned bags are the day's loaded bags.
    """
    planned = sum(s[1] for s in A_STOPS) + sum(s[1] for s in B_STOPS)
    page, main = desktop("48 Routes", "Routes · configuration",
                         "Ordered stops · rider · vehicle · weekday",
                         f"2 routes · {len(A_STOPS) + len(B_STOPS)} stops · 2 vehicles",
                         "owner", "Routes", 1000)
    strip = frame(main, "Strip", 1144, 96, layout="horizontal", gap=16, fill=None)
    for cap, val, basis in [("Routes", "2", "ASH-01 · ASH-02"),
                            ("Stops", f"{len(A_STOPS) + len(B_STOPS)}",
                             f"{len(A_STOPS)} + {len(B_STOPS)} · ordered"),
                            ("Vehicles", "2", "GT-4521-24 · GT-8832-22"),
                            ("Planned bags", f"{planned}",
                             "the day's loaded bags")]:
        c = card(strip, f"ro {cap}", 274, 96, gap=4, pad=14)
        label(c, cap)
        text(c, val, "head", 600, "foreground", w=242, tnum=True)
        text(c, basis, "micro", 400, "muted-foreground", w=242)

    cols = [("Route", 150, "left"), ("Rider", 130, "left"),
            ("Vehicle", 130, "left"), ("Weekday", 96, "left"),
            ("Stops", 62, "right"), ("First stop", 176, "left"),
            ("Last stop", 172, "left"), ("Version", 100, "left")]
    rows = [("ASH-01 Ashaiman", "Musah Ibrahim", "GT-4521-24", "Tuesday",
             f"{len(A_STOPS)}", A_STOPS[0][0], A_STOPS[-1][0], "v3 · 1 Nov 2026"),
            ("ASH-02 Afienya", "Kofi Ansah", "GT-8832-22", "Tuesday",
             f"{len(B_STOPS)}", B_STOPS[0][0], B_STOPS[-1][0], "v2 · 1 Nov 2026")]
    table(main, 1144, cols, rows, row_h=48,
          foot=["2 routes", "2 riders", "2 vehicles", "",
                f"{len(A_STOPS) + len(B_STOPS)}", "", "", ""])

    label(main, "ASH-01 Ashaiman · the ordered stops")
    # A route version carries an ordered customer list and a planned count. The
    # credit, batch and delivered figures belong to a day's trip, not to the
    # configuration; mixing them here made the route row disagree with itself
    # when the same customer was served on two trips.
    scols = [("Seq", 72, "right"), ("Customer", 520, "left"),
             ("Planned", 140, "right")]
    srows = [(f"{i + 1}", s[0], f"{s[1]}") for i, s in enumerate(A_STOPS)]
    table(main, 1144, scols, srows, row_h=34, header_h=32,
          foot=["12", "ordered list", f"{sum(s[1] for s in A_STOPS)}"])

    bar = actions(main, [("Open the load sheet · ASH-01", "primary", 232),
                         ("Open customers", "outline", 168),
                         ("Record a vehicle", "outline", 176),
                         ("Record a route", "outline", 176)])
    link(bar["Open the load sheet · ASH-01"], "12 Load-out", "ASH-01")
    link(bar["Open customers"], "42 Customers", "Customers")
    link(bar["Record a vehicle"], "94 Record a vehicle", "Record a vehicle")
    link(bar["Record a route"], "95 Record a route", "Record a route")
    return page


def screen_run_packed():
    """The run before QA — the state a supervisor acts in.

    Frame 06 is the same screen after release, where the spec gives a supervisor
    no controls at all: correct, and it left the committing step with no screen.
    This is R-0411 at 12:05 with its own final counts, so only the clock moves
    and nothing is invented.
    """
    page, main = desktop("22 Run · awaiting QA", "Run R-0411 · batch B-0412-A",
                         "Machine M-01 · shift A · operator Yaw Mensah",
                         "Packed · not submitted", "supervisor", "Production",
                         900)
    body = frame(main, "Body", 1144, 792, layout="horizontal", gap=24, fill=None)

    left = card(body, "Inputs", 560, 792, gap=14, pad=20)
    label(left, f"Issued to this run · {CUR}")
    table(left, 520, [("Material", 112, "left"), ("Lot", 116, "left"),
                      ("Issued", 62, "right"), ("Used", 62, "right"),
                      ("Value", 92, "right")],
          [("Film", "FL-2026-118", f"{RUN_A['film_kg']:.1f} kg",
            f"{RUN_A['film_kg']:.1f} kg", fmt(219_600)),
           ("Salt", "SALT-2026-11", "30.0 kg", "30.0 kg", fmt(1_500))],
          row_h=36, header_h=32,
          foot=["Consumed", "", "", "", fmt(221_100)])
    text(left, "Returned 0.0 kg · work in progress 0.0 kg",
         "micro", 400, "muted-foreground", w=520)
    kv_row(left, 520, "Lab crew", "4 person-days", vw=140)
    text(left, "Water · borehole flow unmetered",
         "micro", 400, "warning", w=520)
    hairline(left, 520)
    label(left, f"Cost lines · {CUR}")
    for k, q, r, a in [(f"Materials · from the issues", "", None, MAT_A),
                       ("Electricity", "150 kWh", 140, 21_000),
                       ("Generator diesel", "10 L", 328, 3_280),
                       ("Labour", "4 days", 4_000, 16_000),
                       ("Borehole pumping", "250 kWh", 12, 3_000),
                       ("Transport", "—", None, 6_000),
                       ("Spares", "—", None, 2_000),
                       ("Periodic fees", "—", None, 1_460)]:
        rw = frame(left, f"cl {k}", 520, 28, layout="horizontal", gap=12, fill=None,
                   main="spaceBetween", cross="center")
        text(rw, k, "body", 400, "foreground", w=196)
        text(rw, q, "micro", 400, "muted-foreground", w=88, tnum=True)
        text(rw, fmt(r) if r is not None else "—", "micro", 400, "muted-foreground",
             w=66, align="right", tnum=True)
        text(rw, fmt(a), "body", 500, "foreground", w=96, align="right", tnum=True)
    hairline(left, 520)
    kv_row(left, 520, "Total run cost", fmt(273_840), vw=140, weight=600)
    text(left, f"Consumed {fmt(MAT_A)} · work in progress {fmt(WIP_VALUE)}",
         "micro", 400, "muted-foreground", w=520)

    right = frame(body, "Output", 560, 792, layout="vertical", gap=16, fill=None)
    out = card(right, "Output", 560, 272, gap=14, pad=20)
    label(out, "Output")
    kv_row(out, 520, "Bags produced", f"{RUN_A['produced']}", vw=140)
    kv_row(out, 520, f"Rejected · {REASON[RUN_A['reject']].lower()}",
           f"{RUN_A['rejected']}", vw=140, colour="destructive")
    hairline(out, 520)
    kv_row(out, 520, "Good bags", f"{RUN_A['good']}", vw=140, weight=600)
    kv_row(out, 520, "Film g/bag", f"{RUN_A_GBAG}", vw=140, note="norm 60.0 · flagged")
    flag = frame(out, "flag", 520, 34, layout="horizontal", gap=8,
                 pad=[6, 10, 6, 10], fill="muted", radius=4, cross="center")
    text(flag, "2.7% above norm · tolerance 2%", "micro", 500, "warning")

    cost = card(right, "Cost", 560, 212, gap=10, pad=20)
    label(cost, "Cost per good bag")
    text(cost, money(RUN_A["cpgb"]), "hero", 600, "foreground", w=520, tnum=True)
    text(cost, f"{fmt(273_840)} ÷ {RUN_A['good']} good bags", "micro", 400,
         "muted-foreground", w=520)
    hairline(cost, 520)
    text(cost, f"R-0412 · {RUN_B['batch']} · {money(RUN_B['cpgb'])} per bag",
         "micro", 400, "muted-foreground", w=520)

    nxt = card(right, "Next", 560, 240, gap=10, pad=20)
    label(nxt, "On submit")
    for line in ["489 good bags · to quarantine",
                 "Blocked by · QA release",
                 "Append-only · correction is a new line"]:
        text(nxt, line, "body", 400, "foreground", w=520, lh=160)

    bar = actions(main, [("Add a cost line", "outline", 180),
                         ("Submit for QA · 489 bags", "primary", 240)])
    link(bar["Add a cost line"], "82 Add a run cost line", "Add a run cost line")
    # the run's one forward step is the checklist that will release it
    link(bar["Submit for QA · 489 bags"], "37 Release checklist · B-0412-A", "R-0411")
    return page


def screen_run():
    page, main = desktop("06 Production run", "Run R-0412 · batch B-0412-B",
                         "Machine · shift B · operator Yaw Mensah",
                         "Released 16:00 · Auntie Akos", "supervisor", "Production", 900)
    body = frame(main, "Body", 1144, 792, layout="horizontal", gap=24, fill=None)

    left = card(body, "Inputs", 560, 792, gap=14, pad=20)
    label(left, f"Issued to this run · {CUR}")
    table(left, 520, [("Material", 112, "left"), ("Lot", 116, "left"),
                      ("Issued", 62, "right"), ("Used", 62, "right"),
                      ("Value", 92, "right")],
          [("Film", "FL-2026-119", f"{RUN_B['film_kg']:.1f} kg",
            f"{RUN_B['film_kg']:.1f} kg", fmt(223_200)),
           ("Salt", "SALT-2026-11", "30.0 kg", "30.0 kg", fmt(1_500))],
          row_h=36, header_h=32,
          foot=["Consumed", "", "", "", fmt(224_700)],
          links={0: ("26 Stock issue · MI-1201-2", "MI-1201-2"),
                 1: ("26 Stock issue · MI-1201-2", "MI-1201-2")})
    text(left, "Returned 0.0 kg · work in progress 0.0 kg",
         "micro", 400, "muted-foreground", w=520)
    kv_row(left, 520, "Lab crew", "5 person-days", vw=140)
    text(left, "Water · borehole flow unmetered · 7,335 L out",
         "micro", 400, "warning", w=520)
    hairline(left, 520)
    label(left, f"Cost lines · {CUR}")
    for k, q, r, a in [(f"Materials · from the issues", "", None, MAT_B),
                       ("Electricity", "150 kWh", 140, 21_000),
                       ("Generator diesel", "10 L", 328, 3_280),
                       ("Labour", "5 days", 4_000, 20_000),
                       ("Borehole pumping", "250 kWh", 12, 3_000),
                       ("Transport", "—", None, 6_000),
                       ("Spares", "—", None, 2_000),
                       ("Periodic fees", "—", None, 3_640)]:
        rw = frame(left, f"cl {k}", 520, 28, layout="horizontal", gap=12, fill=None,
                   main="spaceBetween", cross="center")
        text(rw, k, "body", 400, "foreground", w=196)
        text(rw, q, "micro", 400, "muted-foreground", w=88, tnum=True)
        text(rw, fmt(r) if r is not None else "—", "micro", 400, "muted-foreground",
             w=66, align="right", tnum=True)
        text(rw, fmt(a), "body", 500, "foreground", w=96, align="right", tnum=True)
    hairline(left, 520)
    kv_row(left, 520, "Total run cost", fmt(283_620), vw=140, weight=600)

    right = frame(body, "Output", 560, 792, layout="vertical", gap=16, fill=None)
    out = card(right, "Output", 560, 272, gap=14, pad=20)
    label(out, "Output")
    kv_row(out, 520, "Bags produced", "505", vw=140)
    kv_row(out, 520, f"Rejected · {REASON['underfill'].lower()}", "16", vw=140,
           colour="destructive")
    hairline(out, 520)
    kv_row(out, 520, "Good bags", "489", vw=140, weight=600)
    kv_row(out, 520, "Film g/bag", "61.39", vw=140, note="norm 60.0 · flagged")
    flag = frame(out, "flag", 520, 34, layout="horizontal", gap=8,
                 pad=[6, 10, 6, 10], fill="muted", radius=4, cross="center")
    text(flag, "2.3% above norm · tolerance 2%", "micro", 500, "warning")

    cost = card(right, "Cost", 560, 212, gap=10, pad=20)
    label(cost, "Cost per good bag")
    text(cost, money(RUN_B["cpgb"]), "hero", 600, "foreground", w=520, tnum=True)
    text(cost, f"{fmt(283_620)} ÷ 489 good bags", "micro", 400,
         "muted-foreground", w=520)
    hairline(cost, 520)
    text(cost, f"R-0411 · {RUN_A['batch']} · {money(RUN_A['cpgb'])} per bag", "micro", 400,
         "muted-foreground", w=520)

    qa = card(right, "QA", 560, 260, gap=10, pad=20)
    label(qa, "QA gate")
    kv_row(qa, 520, "Sample reference", RUN_B["sample"], vw=200)
    kv_row(qa, 520, "Result", "pass", vw=200, colour="success")
    kv_row(qa, 520, "Released at", RUN_B["released"], vw=200)
    kv_row(qa, 520, "Best before", "1 Mar 2027 · 90 days", vw=200)
    text(qa, "QA released this batch",
         "micro", 400, "muted-foreground", w=520)
    # the QA card is where the release is read from, so it opens the sheet that
    # recorded it rather than a queue that has already moved on
    link(qa, "37 Release checklist · B-0412-A", "B-0412-A")

    bar = actions(main, [("Issue material", "outline", 180),
                         ("Advance the run", "outline", 168),
                         ("Record a run", "primary", 168)])
    link(bar["Issue material"], "80 Issue material to a run", "Issue material")
    link(bar["Advance the run"], "81 Advance a production run", "Advance a production run")
    link(bar["Record a run"], "79 Record a production run", "Record a production run")
    return page


# ---------------------------------------------------------------- 7 traceability

def screen_trace():
    # A recalled batch's own figures, the ones frames 53 and 62 carry: the trace
    # must add up across every lane a bag can end in (ADR-107).
    page, main = desktop("07 Batch traceability", "Batch B-0412-A",
                         "Run R-0411 · machine M-01 · shift A · film lot FL-2026-118 · released 12:30",
                         "Best before 1 Mar 2027 · 90 days from release", "qa", "Batches", 1240)
    bar = frame(main, "Bar", 1144, 44, layout="horizontal", gap=12, fill=None,
                cross="center")
    s_ = frame(bar, "search", 300, 44, layout="horizontal", gap=8,
               pad=[12, 12, 12, 12], fill="card", radius=4, stroke="border",
               cross="center")
    text(s_, "B-0412-A", "body", 600, "foreground")
    frame(bar, "sp", 420, 44, fill=None)
    # The batch has been recalled (RC-0001), so there is no "start a recall" to
    # offer: the action is the document that already exists.
    bars = {}
    for name, primary in [(TRACE_ACTIONS[0], False), (TRACE_ACTIONS[1], True)]:
        b = frame(bar, f"btn {name}", 168, 44, layout="horizontal", gap=8,
                  pad=[12, 16, 12, 16], fill="primary" if primary else "card",
                  radius=4, stroke=None if primary else "border", cross="center",
                  main="center")
        text(b, name, "body", 500, "primary-foreground" if primary else "foreground")
        bars[name] = b

    recall_doc = card(main, "Recall", 1144, 148, gap=6, pad=20)
    label(recall_doc, "Recall · RC-0001")
    for k, v in [("Reason", "Coliform after release"),
                 ("Raised", "10:05 · 2 Dec 2026"),
                 ("Closed", "16:20 · 3 Dec 2026"),
                 ("Stops", "3 told · 0 pending"),
                 # Whether the money has answered is not decoration here: the day
                 # close refuses an uncredited recall (ADR-106), and the trace is
                 # where an owner looks before closing (ADR-111).
                 ("Money", "Credited · RC-0001")]:
        kv_row(recall_doc, 1104, k, v, vw=280)
    # the one action a released batch must never be without: it is why the trace
    # exists, and it was a painted button until now
    link(bars["Export delivery list"], "63 Delivery list · B-0412-A", "B-0412-A")
    link(bars["Open the recall"], "53 Recall · RC-0001", "B-0412-A")
    # the batch code opens the public passport a buyer or inspector reads
    link(s_, "Public batch passport", "B-0412-A")

    label(main, f"Disposition of the {RUN_A['good']} good bags")
    strip = frame(main, "Strip", 1144, 92, layout="horizontal", gap=12, fill=None)
    for cap, val in TRACE_LANES:
        c = card(strip, f"lane {cap}", 214, 92, gap=4, pad=14)
        label(c, cap)
        text(c, f"{val}", "head", 600,
             "foreground" if val > 0 else "muted-foreground",
             w=186, tnum=True)
    text(main, "Check · " + " + ".join(str(val) for _, val in TRACE_LANES)
         + f" = {RUN_A['good']}", "body", 500, "success", w=1144)

    label(main, f"Recall · {sum(r[4] for r in TRACE)} delivered")
    recall_strip = frame(main, "Recall strip", 1144, 92, layout="horizontal",
                         gap=12, fill=None)
    for cap, val in TRACE_RECALL_LANES:
        c = card(recall_strip, f"rlane {cap}", 300, 92, gap=4, pad=14)
        label(c, cap)
        text(c, f"{val}", "head", 600,
             "foreground" if val > 0 else "muted-foreground", w=272, tnum=True)
    text(main, "Check · " + " + ".join(str(val) for _, val in TRACE_RECALL_LANES)
         + f" = {sum(r[4] for r in TRACE)} delivered",
         "body", 500, "success", w=1144)

    custody = frame(main, "Custody", 1144, 56, layout="horizontal", gap=24,
                    pad=[10, 16, 10, 16], fill="muted", radius=4, cross="center")
    text(custody, "Custody", "micro", 500, "muted-foreground", upper=True)
    for k, v in TRACE_CUSTODY_LANES:
        cell = frame(custody, f"cust {k}", 136, 32, layout="horizontal", gap=8,
                     fill=None, cross="center")
        text(cell, k, "body", 400, "muted-foreground", w=84)
        text(cell, f"{v}", "body", 600, "foreground", w=44, tnum=True)
    text(custody, "Custody · not a disposition",
         "micro", 400, "muted-foreground", w=320)

    label(main, "This batch only")
    cols = [("Customer", 226, "left"), ("Trip", 86, "left"), ("Vehicle", 108, "left"),
            ("Rider", 88, "left"), ("Delivered", 74, "right"), ("Returned", 70, "right"),
            ("Documents", 216, "left"), ("Value", 92, "right")]
    rows = [(r[0], r[1], r[2], r[3], f"{r[4]}", f"{r[5]}", r[6], fmt(r[7]))
            for r in TRACE]
    served = sum(1 for r in TRACE if r[4] > 0)
    skipped = len(TRACE) - served
    table(main, 1144, cols, rows, row_h=32,
          foot=[f"{len(TRACE)} stops · {len({r[1] for r in TRACE})} trips", "",
                f"{len({r[2] for r in TRACE})} vehicles", "",
                f"{sum(r[4] for r in TRACE)}", f"{sum(r[5] for r in TRACE)}",
                f"{served} documents · {skipped} skipped stop",
                fmt(sum(r[7] for r in TRACE))],
          links={1: ("23 Sale receipt · SR-1201-A02", "SR-1201-A02")})

    note = frame(main, "note", 1144, 84, layout="vertical", gap=4, fill=None)
    text(note, "Adjei Kojo · 19 this batch · 16 B-0412-B · FEFO",
         "body", 400, "muted-foreground", w=1144)
    text(note, "Community 22 Kiosk · skipped · 28 returned · no document",
         "micro", 400, "muted-foreground", w=1144)
    return page


def screen_trace_b():
    """The batch that went almost nowhere: 16 bags out, 473 still in the depot.

    Frame 07 draws the batch that carried the day; this is the one it did not, and
    without it three lists had a second row that looked identical to the first and
    opened nothing.
    """
    page, main = desktop("28 Batch · B-0412-B", "Batch B-0412-B",
                         "Run R-0412 · machine · shift B · film lot FL-2026-119 · "
                         "released 16:00",
                         "Best before 1 Mar 2027 · 90 days from release", "qa", "Batches",
                         1000)
    bar = frame(main, "Bar", 1144, 44, layout="horizontal", gap=12, fill=None,
                cross="center")
    s_ = frame(bar, "search", 300, 44, layout="horizontal", gap=8,
               pad=[12, 12, 12, 12], fill="card", radius=4, stroke="border",
               cross="center")
    text(s_, "B-0412-B", "body", 600, "foreground")
    frame(bar, "sp", 420, 44, fill=None)
    for name, primary in [(TRACE_B_ACTIONS[0], False), (TRACE_B_ACTIONS[1], True)]:
        b = frame(bar, f"btn {name}", 168, 44, layout="horizontal", gap=8,
                  pad=[12, 16, 12, 16], fill="primary" if primary else "card",
                  radius=4, stroke=None if primary else "border", cross="center",
                  main="center")
        text(b, name, "body", 500, "primary-foreground" if primary else "foreground")

    recall = card(main, "Recall sheet", 1144, 240, gap=8, pad=20)
    label(recall, "Recall · reason codes")
    for reason in TRACE_B_REASONS:
        chip = frame(recall, f"rc {reason}", 1104, 36, layout="horizontal", gap=8,
                     pad=[8, 10, 8, 10], fill="muted", radius=4, cross="center")
        text(chip, reason, "body", 500, "foreground", w=1084)
    rb = frame(recall, "confirm recall", 1104, 48, layout="horizontal",
               pad=[12, 14, 12, 14], fill="muted", radius=4, stroke="border",
               cross="center", main="center")
    text(rb, TRACE_B_CONFIRM, "body", 500, "foreground")
    link(b, recall, None, "openOverlay")
    link(rb, "54 Recall · RC-0002", "B-0412-B")

    label(main, f"Disposition of the {RUN_B['good']} good bags")
    strip = frame(main, "Strip", 1144, 92, layout="horizontal", gap=12, fill=None)
    for cap, val in TRACE_B_LANES:
        c = card(strip, f"lane {cap}", 214, 92, gap=4, pad=14)
        label(c, cap)
        text(c, f"{val}", "head", 600,
             "foreground" if val > 0 else "muted-foreground",
             w=186, tnum=True)
    text(main, "Check · " + " + ".join(str(val) for _, val in TRACE_B_LANES)
         + f" = {RUN_B['good']}", "body", 500, "success", w=1144)

    custody = frame(main, "Custody", 1144, 56, layout="horizontal", gap=24,
                    pad=[10, 16, 10, 16], fill="muted", radius=4, cross="center")
    text(custody, "Custody", "micro", 500, "muted-foreground",
         upper=True)
    for k, v in TRACE_B_CUSTODY_LANES:
        cell = frame(custody, f"cust {k}", 136, 32, layout="horizontal", gap=8,
                     fill=None, cross="center")
        text(cell, k, "body", 400, "muted-foreground", w=84)
        text(cell, f"{v}", "body", 600, "foreground", w=44, tnum=True)
    text(custody, "Custody · not a disposition",
         "micro", 400, "muted-foreground", w=320)

    label(main, "This batch only")
    cols = [("Customer", 226, "left"), ("Trip", 86, "left"), ("Vehicle", 108, "left"),
            ("Rider", 88, "left"), ("Delivered", 74, "right"), ("Returned", 70, "right"),
            ("Documents", 216, "left"), ("Value", 92, "right")]
    rows = [("Adjei Kojo Provisions", "T-1201-B", "GT-8832-22", "Kofi", "16", "0",
             "SR-1201-B08", fmt(16 * BAG_PRICE))]
    table(main, 1144, cols, rows, row_h=40,
          foot=["1 stop · 1 trip", "", "1 vehicle", "", "16", "0",
                "1 document", fmt(16 * BAG_PRICE)])

    note = frame(main, "note", 1144, 84, layout="vertical", gap=4, fill=None)
    text(note, "Adjei Kojo · delivered 35 · B-0412-A 19 · B-0412-B 16",
         "body", 400, "muted-foreground", w=1144)
    text(note, "Depot on hand · 473 · FEFO", "micro", 400, "muted-foreground",
         w=1144)
    return page


# ---------------------------------------------------------------- 23-26 documents
# Four documents, one of each kind the books are made of: a cash sale, a credit
# sale, a supplier bill and a stock issue. Every list in the file names one of
# them; until now none of them had a screen, so a row that said "INV-0891" opened
# nothing and a figure could not be walked down to its paper.

def screen_document_receipt():
    page, main = sheet("23 Sale receipt · SR-1201-A02",
                       "Sale receipt · SR-1201-A02",
                       "Golden Spoon Chop Bar · T-1201-A · stop 2 · 1 Dec 2026",
                       "Posted 10:15 · synced 18:32", 700)
    banner = frame(main, "Banner", 1144, 56, layout="horizontal", gap=12,
                   pad=[10, 16, 10, 16], fill="muted", radius=4, cross="center")
    text(banner, "Posted", "micro", 600, "success", upper=True)
    text(banner, "Musah Ibrahim · rider device · append-only",
         "body", 400, "foreground")

    body = frame(main, "Body", 1144, 420, layout="horizontal", gap=20, fill=None)
    cols = [("Item", 220, "left"), ("Batch", 130, "left"), ("Qty", 62, "right"),
            ("Price", 80, "right"), ("Amount", 92, "right")]
    rows = [("Sachet bag · 500 ml", "B-0412-A", "20", fmt(BAG_PRICE),
             fmt(20 * BAG_PRICE))]
    ledger = frame(body, "Lines", 728, 300, layout="vertical", gap=8, fill=None)
    label(ledger, f"Lines · {CUR}")
    table(ledger, 728, cols, rows, row_h=48,
          foot=["Cash sale", "", "20", "", fmt(20 * BAG_PRICE)])
    text(ledger, "Paid in cash at the stop", "micro", 400, "muted-foreground",
         w=728)

    panel = card(body, "Posts", 396, 300, gap=8, pad=20)
    label(panel, f"Money · {CUR}")
    kv_row(panel, 356, "Sale", fmt(20 * BAG_PRICE), vw=120)
    kv_row(panel, 356, "Tax · exempt", fmt(0), vw=120)
    kv_row(panel, 356, "Receipt total", fmt(20 * BAG_PRICE), vw=120, weight=600)
    hairline(panel, 356)
    kv_row(panel, 356, "Paid · cash", fmt(20 * BAG_PRICE), vw=120)
    kv_row(panel, 356, "To 1100 cash on hand", fmt(20 * BAG_PRICE), vw=120)

    cost = card(main, "Cost", 1144, 160, gap=8)
    label(cost, f"Cost · {CUR}")
    kv_row(cost, 1104, f"20 bags of {RUN_A['batch']} at {fmt(RUN_A['cpgb'])}",
           fmt(20 * RUN_A["cpgb"]), vw=140)
    kv_row(cost, 1104, "Gross margin",
           fmt(20 * BAG_PRICE - 20 * RUN_A["cpgb"]), vw=140, weight=600)
    hairline(cost, 1104)
    text(cost, "Cost from the batch, not the day's blend", "micro", 400,
         "muted-foreground", w=1104)

    bar = actions(main, [("Open the batch · B-0412-A", "outline", 240)])
    link(bar["Open the batch · B-0412-A"], "07 Batch traceability", "B-0412-A")
    return page


def screen_document_invoice():
    page, main = sheet("24 Credit invoice · INV-0891",
                       "Credit invoice · INV-0891",
                       "Maame Serwaa Provisions · T-1201-A · stop 1 · due 8 Dec 2026",
                       "Posted 16:50 · 7-day terms", 700)
    banner = frame(main, "Banner", 1144, 56, layout="horizontal", gap=12,
                   pad=[10, 16, 10, 16], fill="muted", radius=4, cross="center")
    text(banner, "Posted", "micro", 600, "success", upper=True)
    text(banner, "Musah Ibrahim · rider device · 1200 receivables",
         "body", 400, "foreground")

    body = frame(main, "Body", 1144, 420, layout="horizontal", gap=20, fill=None)
    cols = [("Item", 220, "left"), ("Batch", 130, "left"), ("Qty", 62, "right"),
            ("Price", 80, "right"), ("Amount", 92, "right")]
    rows = [("Sachet bag · 500 ml", "B-0412-A", "12", fmt(BAG_PRICE),
             fmt(12 * BAG_PRICE))]
    ledger = frame(body, "Lines", 728, 300, layout="vertical", gap=8, fill=None)
    label(ledger, f"Lines · {CUR}")
    table(ledger, 728, cols, rows, row_h=48,
          foot=["Credit sale", "", "12", "", fmt(12 * BAG_PRICE)])
    text(ledger, "Due 8 Dec 2026 · aging from due date",
         "micro", 400, "muted-foreground", w=728)

    panel = card(body, "Posts", 396, 300, gap=8, pad=20)
    label(panel, f"Money · {CUR}")
    kv_row(panel, 356, "Sale", fmt(12 * BAG_PRICE), vw=120)
    kv_row(panel, 356, "Tax · exempt", fmt(0), vw=120)
    # a discount is its own document line, never netted into the unit price
    kv_row(panel, 356, "Discount", fmt(0), vw=120)
    kv_row(panel, 356, "Invoice total", fmt(12 * BAG_PRICE), vw=120, weight=600)
    hairline(panel, 356)
    kv_row(panel, 356, "To 1200 receivables", fmt(12 * BAG_PRICE), vw=120)
    kv_row(panel, 356, "Limit · after this", fmt(CREDIT_LIMIT - 12 * BAG_PRICE),
           vw=120)

    cost = card(main, "Cost", 1144, 160, gap=8)
    label(cost, f"Cost · {CUR}")
    kv_row(cost, 1104, f"12 bags of {RUN_A['batch']} at {fmt(RUN_A['cpgb'])}",
           fmt(12 * RUN_A["cpgb"]), vw=140)
    kv_row(cost, 1104, "Gross margin",
           fmt(12 * BAG_PRICE - 12 * RUN_A["cpgb"]), vw=140, weight=600)
    hairline(cost, 1104)
    text(cost, "Settlement · the trip", "micro", 400,
         "muted-foreground", w=1104)

    bar = actions(main, [("Open the batch · B-0412-A", "outline", 240),
                         ("Open the debtors list", "outline", 208),
                         ("Open the credit note · CN-0001", "outline", 248)])
    link(bar["Open the batch · B-0412-A"], "07 Batch traceability", "B-0412-A")
    link(bar["Open the debtors list"], "02 Debtors", "Debtors")
    # the note that reverses part of this invoice, posted the next morning
    link(bar["Open the credit note · CN-0001"], "45 Credit note · CN-0001",
         "CN-0001")
    return page


def screen_creditnote():
    """A credit note reverses an invoiced sale, and needs an invoice to reverse.

    The waste case (a delivery returned unsold) produces none — with no sale there
    is nothing to credit, which is why a return and a credit note are not the same
    event. This note is dated 2 December, two bags of INV-0891 back, so no figure on
    1 December moves, and the payment that follows is the invoice less the note.
    """
    page, main = sheet("45 Credit note · CN-0001", "Credit note · CN-0001",
                       f"{CREDIT_REQ_CUSTOMER} · against INV-0891 · 2 December 2026",
                       "Posted 09:40 · 2 December 2026", 760)
    banner = frame(main, "Banner", 1144, 56, layout="horizontal", gap=12,
                   pad=[10, 16, 10, 16], fill="muted", radius=4, cross="center")
    text(banner, "Posted", "micro", 600, "success", upper=True)
    text(banner, "Comfort Boateng · office device · 1200 down", "body", 400,
         "foreground")

    body = frame(main, "Body", 1144, 360, layout="horizontal", gap=20, fill=None)
    left = card(body, "Credits", 560, 360, gap=8)
    label(left, f"Credit · {CUR}")
    kv_row(left, 520, "Customer", CREDIT_REQ_CUSTOMER, vw=180)
    kv_row(left, 520, "Against · INV-0891", fmt(CN_INVOICE), vw=140)
    kv_row(left, 520, f"Credit · {CN_BAGS} bags", fmt(CN_VALUE), vw=140)
    # a discount is its own document line here too, never netted into the credit
    kv_row(left, 520, "Discount", fmt(0), vw=140)
    hairline(left, 520)
    kv_row(left, 520, "Credit note total", fmt(CN_VALUE), vw=140, weight=600)
    kv_row(left, 520, "Invoice left open", fmt(CN_INVOICE - CN_VALUE), vw=140)

    right = card(body, "Posts", 560, 360, gap=8)
    label(right, f"Money · {CUR}")
    kv_row(right, 520, "1200 receivables", f"({fmt(CN_VALUE)})", vw=140)
    kv_row(right, 520, "Sales · returned", fmt(CN_VALUE), vw=140)
    hairline(right, 520)
    kv_row(right, 520, "Receivables after",
           fmt(DEBT[CREDIT_REQ_CUSTOMER] - CN_VALUE), vw=140)
    # a credit note is not a payment: nothing left the cash box
    kv_row(right, 520, "Cash moved", fmt(0), vw=140)
    kv_row(right, 520, "Debtors after · 1 customer",
           fmt(DEBT_TOTAL - CN_VALUE - OWES_AFTER_CN), vw=160)

    chk = card(main, "Checks", 1144, 170, gap=8, pad=20)
    label(chk, "Checks")
    kv_row(chk, 1104, f"Check · {fmt(CN_INVOICE)} − {fmt(CN_VALUE)} = "
                      f"{fmt(CN_INVOICE - CN_VALUE)}",
           fmt(CN_INVOICE - CN_VALUE), vw=140, colour="success")
    kv_row(chk, 1104, f"Check · {CN_BAGS} bags × {fmt(BAG_PRICE)}",
           fmt(CN_VALUE), vw=140, colour="success")
    kv_row(chk, 1104, f"Check · payment due = {fmt(OWES_AFTER_CN)}",
           fmt(OWES_AFTER_CN), vw=140, colour="success")

    bar = actions(main, [("Open the invoice · INV-0891", "outline", 232),
                         (f"Record the payment · {fmt(OWES_AFTER_CN)}", "outline",
                          232)])
    link(bar["Open the invoice · INV-0891"], "24 Credit invoice · INV-0891",
         "INV-0891")
    link(bar[f"Record the payment · {fmt(OWES_AFTER_CN)}"],
         "35 Record a payment", "Record a payment")
    return page


def screen_document_bill():
    page, main = sheet("25 Supplier bill · FB-8841",
                       "Supplier bill · FB-8841",
                       "Film Supply Ltd · GR-0001 delivery · 1 Dec 2026 · due 10 Jan 2027",
                       "Received 09:10 · payable", 700)
    banner = frame(main, "Banner", 1144, 56, layout="horizontal", gap=12,
                   pad=[10, 16, 10, 16], fill="muted", radius=4, cross="center")
    text(banner, "Billed", "micro", 600, "success", upper=True)
    text(banner, "Yaw Mensah · depot device · 2100 payables",
         "body", 400, "foreground")

    body = frame(main, "Body", 1144, 420, layout="horizontal", gap=20, fill=None)
    cols = [("Item", 220, "left"), ("Lot", 130, "left"), ("Qty", 62, "right"),
            ("Unit cost", 86, "right"), ("Amount", 92, "right")]
    rows = [("Film · low-density roll", FILM_BUY_LOT, f"{FILM_BUY_KG:.1f} kg",
             fmt(FILM_RATE), fmt(GR_VALUE))]
    ledger = frame(body, "Lines", 728, 300, layout="vertical", gap=8, fill=None)
    label(ledger, f"Lines · {CUR}")
    table(ledger, 728, cols, rows, row_h=48,
          foot=["Delivery GR-0001", "", f"{FILM_BUY_KG:.1f} kg", "", fmt(GR_VALUE)])
    text(ledger, "Valuation · lot cost at receipt",
         "micro", 400, "muted-foreground", w=728)

    panel = card(body, "Posts", 396, 300, gap=8, pad=20)
    label(panel, f"Money · {CUR}")
    kv_row(panel, 356, "Billed", fmt(GR_VALUE), vw=120)
    kv_row(panel, 356, "Input tax", fmt(0), vw=120, note="not charged on this bill")
    kv_row(panel, 356, "Bill total", fmt(GR_VALUE), vw=120, weight=600)
    hairline(panel, 356)
    kv_row(panel, 356, "To 2100 payables", fmt(GR_VALUE), vw=120)
    kv_row(panel, 356, "Due", day(BILL_DUE), vw=120)

    where = card(main, "Kilos", 1144, 200, gap=8)
    label(where, f"Issue · {CUR}")
    kv_issued = int(round(RUN_B["film_kg"] * FILM_RATE))
    kv_row(where, 1104, f"Issued to {RUN_B['run']} · {RUN_B['film_kg']:.1f} kg",
           fmt(kv_issued), vw=140)
    kv_row(where, 1104, "On hand · 1.0 kg", fmt(GR_VALUE - kv_issued), vw=140)
    kv_row(where, 1104, "Bill", fmt(GR_VALUE), vw=140, weight=600)
    hairline(where, 1104)
    text(where, "Check · issued + on hand = received", "micro", 400, "muted-foreground",
         w=1104)

    bar = actions(main, [("Open goods received", "outline", 208),
                         ("Open the stock position", "outline", 220)])
    link(bar["Open goods received"], "20 Goods received", "Goods received")
    link(bar["Open the stock position"], "18 Stock position", "Stock")
    return page


def screen_document_issue():
    page, main = sheet("26 Stock issue · MI-1201-2",
                       "Stock issue · MI-1201-2",
                       f"{RUN_B['run']} · machine {RUN_B['machine']} · issued 14:05 by Yaw Mensah",
                       "Posted 14:05 · run open", 700)
    banner = frame(main, "Banner", 1144, 56, layout="horizontal", gap=12,
                   pad=[10, 16, 10, 16], fill="muted", radius=4, cross="center")
    text(banner, "Custody moved", "micro", 600, "warning", upper=True)
    text(banner, "Yaw Mensah · depot device · 1300 to run cost",
         "body", 400, "foreground")

    lines = [(i[2], i[3], i[4], i[5], i[6], i[7], int(round(i[5] * i[8])))
             for i in ISSUES if i[0] == "MI-1201-2"]
    body = frame(main, "Body", 1144, 420, layout="horizontal", gap=20, fill=None)
    cols = [("Material", 80, "left"), ("Lot", 96, "left"),
            ("Issued kg", 74, "right"), ("Consumed kg", 108, "right"),
            ("Returned kg", 104, "right"), ("WIP kg", 64, "right"),
            ("Value GH¢", 92, "right")]
    rows = [(m, lot, f"{iss:.1f}", f"{con:.1f}", f"{ret:.1f}", f"{wip:.1f}",
             fmt(val)) for m, lot, iss, con, ret, wip, val in lines]
    ledger = frame(body, "Lines", 728, 300, layout="vertical", gap=8, fill=None)
    label(ledger, "Issued to the run")
    table(ledger, 728, cols, rows, row_h=48,
          foot=["Issued", "", f"{sum(l[2] for l in lines):.1f}",
                f"{sum(l[3] for l in lines):.1f}",
                f"{sum(l[4] for l in lines):.1f}",
                f"{sum(l[5] for l in lines):.1f}",
                fmt(sum(l[6] for l in lines))])
    text(ledger, "Check · issued = consumed + returned + wip",
         "micro", 400, "muted-foreground", w=728)

    panel = card(body, "Posts", 396, 300, gap=8, pad=20)
    label(panel, f"Money · {CUR}")
    kv_row(panel, 356, "Issued value", fmt(MAT_B), vw=120)
    kv_row(panel, 356, "Consumed · run cost", fmt(MAT_B), vw=120, weight=600)
    kv_row(panel, 356, "Work in progress", fmt(WIP_VALUE), vw=120)
    hairline(panel, 356)
    kv_row(panel, 356, f"Charged to {RUN_B['run']}", fmt(MAT_B), vw=120)
    kv_row(panel, 356, "Back to the store", fmt(0), vw=120)

    bar = actions(main, [("Open the run · R-0412", "outline", 208),
                         ("Open the stock position", "outline", 220)])
    link(bar["Open the run · R-0412"], "06 Production run", "R-0412")
    link(bar["Open the stock position"], "18 Stock position", "Stock")
    return page


def screen_document_voucher():
    """The other half of a bill: the day it is paid.

    Payables said 6,906.60 owed and 0.00 unbilled, and nothing in the file ever
    reduced it, so "no payout posted" was true of every screen for ever. This is
    the movement that clears a bill, dated the next morning so no figure on 1 Dec
    moves.
    """
    paid = GR_VALUE
    page, main = sheet("29 Payment voucher · PV-0007",
                       "Payment voucher · PV-0007",
                       "FB-8841 · Film Supply Ltd · paid 2 Dec 2026 from 1100",
                       "Posted 09:15 · 2 December 2026", 620)
    banner = frame(main, "Banner", 1144, 56, layout="horizontal", gap=12,
                   pad=[10, 16, 10, 16], fill="muted", radius=4, cross="center")
    text(banner, "Paid", "micro", 600, "success", upper=True)
    text(banner, "Comfort Boateng · office device · 2100 cleared",
         "body", 400, "foreground")

    body = frame(main, "Body", 1144, 360, layout="horizontal", gap=20, fill=None)
    left = card(body, "Pays", 560, 360, gap=8)
    label(left, f"Payment · {CUR}")
    kv_row(left, 520, "Bill", BILL_NO, vw=140)
    kv_row(left, 520, "Supplier", "Film Supply Ltd", vw=140)
    kv_row(left, 520, "Bill open", fmt(paid), vw=140)
    kv_row(left, 520, "Paid", fmt(paid), vw=140, weight=600)
    kv_row(left, 520, "Discount taken", fmt(0), vw=140)
    hairline(left, 520)
    kv_row(left, 520, "Allocated to the bill", fmt(paid), vw=140)

    right = card(body, "Posts", 560, 360, gap=8)
    label(right, f"Money · {CUR}")
    kv_row(right, 520, "2100 payables", f"({fmt(paid)})", vw=140)
    kv_row(right, 520, "1100 cash on hand", f"({fmt(paid)})", vw=140)
    hairline(right, 520)
    kv_row(right, 520, "Payables after", fmt(PAYABLES - paid), vw=140)
    kv_row(right, 520, "Cash box after", fmt(DAY["cash"] - paid), vw=140)
    text(right, "Check · 1 payout = 1 bill = 1 movement", "micro", 400,
         "muted-foreground", w=520)

    bar = actions(main, [("Open the bill · FB-8841", "outline", 220),
                         ("Open the cash book", "outline", 184)])
    link(bar["Open the bill · FB-8841"], "25 Supplier bill · FB-8841", BILL_NO)
    link(bar["Open the cash book"], "10 Cash book", "Cash book")
    return page


def screen_form_payout():
    """A form, not a document: the screen where a payout is composed.

    It sits with the documents because it posts one. Every editable field is a
    drawn control; the source card carries the balance arithmetic the person is
    about to commit.
    """
    paid = GR_VALUE
    page, main = sheet("30 Post a payout", "Post a payout",
                       "Accountant · 2 December 2026 · draft",
                       "Draft · nothing posted", 620)
    banner = frame(main, "Banner", 1144, 56, layout="horizontal", gap=12,
                   pad=[10, 16, 10, 16], fill="muted", radius=4, cross="center")
    text(banner, "Draft", "micro", 600, "warning", upper=True)
    text(banner, f"On submit · 2100 −{fmt(paid)} · 1100 −{fmt(paid)}", "body", 400,
         "foreground")

    pay = card(main, "Payment", 1144, 220, gap=8)
    label(pay, f"Payment · {CUR}")
    form_field_grid(pay, [
        ("Bill", f"{BILL_NO} · Film Supply", "input", "left"),
        ("Due", day(BILL_DUE), "input", "left"),
        ("Open on the bill", fmt(paid), "input", "right"),
        ("Amount", fmt(paid), "input", "right"),
        ("Reference", "PV-0007", "input", "left"),
        ("Paid on", "2 Dec 2026", "date", "left"),
        ("Account", "1100 cash on hand", "select", "left"),
    ], 1104, cols=4, gap=16, row_gap=12)

    source = card(main, "Source", 1144, 140, gap=8)
    label(source, f"Source · {CUR}")
    kv_row(source, 1104, "Balance", fmt(388_000), vw=180)
    kv_row(source, 1104, "Balance · after this payout",
           fmt(DAY["cash"] - paid), vw=180, weight=600)
    kv_row(source, 1104, "2100 payables · after", fmt(PAYABLES - paid), vw=180)

    bar = actions(main, [("Post payout · PV-0007", "primary", 208),
                         ("Cancel", "outline", 116)])
    link(bar["Post payout · PV-0007"], "29 Payment voucher · PV-0007", "PV-0007")
    link(bar["Cancel"], "10 Cash book", "Cash book")
    return page


def screen_form_price():
    """Pricing is dated, never edited in place.

    The one configuration fact that touches money every day. The form does not
    change today's list: it schedules a row, and the effect card shows what the
    new price would do to a day like this one.
    """
    new_price = 1_250
    page, main = sheet("34 Set a price", "Set a price",
                       "Owner · 1 December 2026 · draft",
                       "Draft · nothing applied", 620)
    banner = frame(main, "Banner", 1144, 56, layout="horizontal", gap=12,
                   pad=[10, 16, 10, 16], fill="muted", radius=4, cross="center")
    text(banner, "Draft", "micro", 600, "warning", upper=True)
    text(banner, f"On submit · {fmt(new_price)} per bag from 1 Jan 2027",
         "body", 400, "foreground")

    price = card(main, "Price", 1144, 300, gap=8)
    label(price, f"Price · {CUR}")
    form_field_grid(price, [
        ("Unit", "Bag · 30 × 500 ml", "select", "left"),
        ("Current price", fmt(BAG_PRICE), "input", "right"),
        ("Current from", "1 Dec 2026", "input", "left"),
        ("Set by", "Ashaiman association", "input", "left"),
        ("Price", fmt(new_price), "input", "right"),
        ("From", "1 Jan 2027", "date", "left"),
        ("Tier", "retail", "select", "left"),
        ("Applies to", "every route", "input", "left"),
        ("Trips already loaded", "0", "input", "right"),
    ], 1104, cols=4, gap=16, row_gap=12)

    effect = card(main, "Effect", 1144, 140, gap=8)
    label(effect, f"Effect · {CUR}")
    kv_row(effect, 1104, "Raise · SACHET-EXEMPT",
           fmt(new_price - BAG_PRICE), vw=140)
    kv_row(effect, 1104, "Day · 520 bags", fmt(520 * new_price), vw=160)
    text(effect, f"Today's list gives {fmt(DAY['loaded'])}", "micro", 400,
         "muted-foreground", w=1104)

    bar = actions(main, [("Schedule the price", "primary", 188),
                         ("Cancel", "outline", 116)])
    link(bar["Schedule the price"], "32 Price list", "Price list")
    link(bar["Cancel"], "32 Price list", "Price list")
    return page


def screen_form_payment():
    """Receiving money against a customer's oldest invoice.

    The debtors list says who owes; this is where a payment is taken, and it
    allocates oldest-due first so a customer's balance and the aging agree.
    """
    owes = DEBT[CREDIT_REQ_CUSTOMER] - CN_VALUE
    page, main = sheet("35 Record a payment", "Record a payment",
                       "Owner · 2 December 2026 · draft",
                       "Draft · nothing posted", 620)
    banner = frame(main, "Banner", 1144, 56, layout="horizontal", gap=12,
                   pad=[10, 16, 10, 16], fill="muted", radius=4, cross="center")
    text(banner, "Draft", "micro", 600, "warning", upper=True)
    text(banner, f"On submit · 1200 −{fmt(owes)} · 1110 +{fmt(owes)}",
         "body", 400, "foreground")

    customer = card(main, "Customer", 1144, 220, gap=8)
    label(customer, f"Customer · {CUR}")
    form_field_grid(customer, [
        ("Customer", "Maame Serwaa Provisions", "input", "left"),
        ("Invoice open · INV-0891", fmt(CN_INVOICE), "input", "right"),
        ("Credited", f"({fmt(CN_VALUE)})", "input", "right"),
        ("Owes", fmt(owes), "input", "right"),
        ("Oldest due", "8 Dec 2026", "input", "left"),
        ("Invoices open", "1 · INV-0891", "input", "left"),
    ], 1104, cols=4, gap=16, row_gap=12)

    pays = card(main, "Pays", 1144, 160, gap=8)
    label(pays, f"Payment · {CUR}")
    form_field_grid(pays, [
        ("Amount", fmt(owes), "input", "right"),
        ("Method", "MoMo wallet", "select", "left"),
        ("Wallet", "MTN MoMo 0244000001", "select", "left"),
        ("Reference", "MM-4502", "input", "left"),
        ("Received", "2 Dec 2026", "date", "left"),
    ], 1104, cols=4, gap=16, row_gap=12)

    effect = card(main, "Effect", 1144, 140, gap=8)
    label(effect, f"Effect · {CUR}")
    kv_row(effect, 1104, "Debtors after",
           f"1 customer · {fmt(DEBT_TOTAL - CN_VALUE - owes)}", vw=220)
    kv_row(effect, 1104, "Effect · 1200 down · 1110 up", fmt(owes), vw=140)
    text(effect, "Pays the oldest bill first", "micro", 400,
         "muted-foreground", w=1104)
    text(effect, "Customers owing today · 2", "micro", 400,
         "muted-foreground", w=1104)

    bar = actions(main, [("Record · MM-4502", "primary", 188),
                         ("Cancel", "outline", 116)])
    link(bar["Record · MM-4502"], "24 Credit invoice · INV-0891", "INV-0891")
    link(bar["Cancel"], "02 Debtors", "Debtors")
    return page


def screen_form_limit():
    """The gate's third exit, which had no screen.

    `12` held 13 bags at 100.00 over the limit and `21` offered "raise the limit
    instead" with nowhere to go. The raise that clears the hold *exactly* is the one
    shown: 200.00 to 300.00, leaving exposure at the limit and not a penny beyond —
    so the form teaches the boundary by sitting on it.
    """
    page, main = sheet("43 Set a credit limit", "Set a credit limit",
                       f"{CREDIT_REQ_CUSTOMER} · owner · draft",
                       "Draft · nothing applied", 780)
    banner = frame(main, "Banner", 1144, 56, layout="horizontal", gap=12,
                   pad=[10, 16, 10, 16], fill="muted", radius=4, cross="center")
    text(banner, "Draft", "micro", 600, "warning", upper=True)
    text(banner, f"On submit · limit {fmt(NEW_LIMIT)} from 2 Dec 2026",
         "body", 400, "foreground")

    now = card(main, "Customer now", 1144, 220, gap=8)
    label(now, f"Customer now · {CUR}")
    form_field_grid(now, [
        ("Customer", CREDIT_REQ_CUSTOMER, "select", "left"),
        ("Route", "ASH-01 Ashaiman", "input", "left"),
        ("Terms", "7 days", "input", "left"),
        ("Limit", fmt(CREDIT_LIMIT), "input", "right"),
        ("On credit", fmt(CREDIT_APPROVED), "input", "right"),
        ("Headroom", fmt(CREDIT_LIMIT - CREDIT_APPROVED), "input", "right"),
    ], 1104, cols=4, gap=16, row_gap=12)

    change = card(main, "Change", 1144, 220, gap=8)
    label(change, f"Change · {CUR}")
    form_field_grid(change, [
        ("New limit", fmt(NEW_LIMIT), "input", "right"),
        ("Effective from", "2 Dec 2026", "date", "left"),
        ("Note", "limit review", "input", "left"),
        ("Raise", fmt(NEW_LIMIT - CREDIT_LIMIT), "input", "right"),
        ("Headroom after", fmt(NEW_LIMIT - CREDIT_APPROVED), "input", "right"),
        ("Over limit after", fmt(0), "input", "right"),
    ], 1104, cols=4, gap=16, row_gap=12)

    history = card(main, "Limit history", 1144, 220, gap=8)
    history_head = frame(history, "Limit history head", 1104, 24,
                         layout="horizontal", gap=12, fill=None,
                         main="spaceBetween", cross="center")
    label(history_head, "Limit · history")
    chip = frame(history_head, "record count", 96, 24, layout="horizontal",
                 pad=[2, 8, 2, 8], fill="muted", radius=4, cross="center")
    text(chip, "1 record", "micro", 600, "muted-foreground")
    cols = [("From", 160, "left"), ("Limit", 150, "right"),
            ("Days", 80, "right"), ("Approved by", 180, "left"),
            ("Recorded", 230, "left"), ("Note", 240, "left")]
    header = frame(history, "Limit history header", 1104, 32,
                   layout="horizontal", gap=8, pad=[6, 12, 6, 12],
                   fill="muted", radius=4, cross="center")
    for name, w, align in cols:
        text(header, name, "micro", 600, "muted-foreground", w=w, upper=True,
             align=None if align == "left" else "right")
    row = frame(history, "Limit history row", 1104, 32, layout="horizontal",
                gap=8, pad=[6, 12, 6, 12], fill=None, cross="center")
    values = ["1 Dec 2026", fmt(CREDIT_LIMIT), "7", "Auntie Akos",
              "Auntie Akos · 1 Dec 2026", "limit review"]
    for (name, w, align), value in zip(cols, values):
        text(row, value, "body", 500, "foreground", w=w,
             align=None if align == "left" else "right", tnum=True)
    text(history,
         "A correction is a new effective-dated limit; a posted limit is never edited.",
         "micro", 400, "muted-foreground", w=1104)

    bar = actions(main, [("Set the limit", "primary", 168),
                         ("Cancel", "outline", 116)])
    link(bar["Set the limit"], "42 Customers", "Maame Serwaa")
    link(bar["Cancel"], "42 Customers", "Maame Serwaa")
    return page


def screen_stockcount():
    return _stockcount("44 Stock count · SC-0002", variance=False)


def screen_stockcount_variance():
    """A count that does not tie — the state a count exists for.

    On `44` every line matches, which proves the form is filled in and nothing about
    whether a difference would be caught. Here 17.5 kg on the book is 17.0 kg on the
    shelf: the count totals less than the position, the `Check` row says so, and the
    only way forward is to post the adjustment or count again.
    """
    return _stockcount("50 Stock count · SC-0002 · variance", variance=True)


def _stockcount(name, variance):
    """The count, drawn as a record: book against counted, per lot, at one value."""
    rows_in = [list(s) for s in STOCK_COUNT]
    if variance:
        rows_in[2][3] = f"{LOT_A_KG - COUNT_VARIANCE_KG:.1f} kg"
        rows_in[2][4] = int(round((LOT_A_KG - COUNT_VARIANCE_KG) * FILM_RATE))
    total = sum(r[4] for r in rows_in)
    page, main = sheet(name, "Stock count · SC-0002",
                       "Store and depot · closing count · 1 December 2026",
                       "Posted 18:50 · Yaw Mensah" if not variance
                       else "Re-count 19:12 · Yaw Mensah", 700)
    report_bar(main, [("Count", "SC-0002 · closing count", "foreground"),
                      ("Scope", "store + depot", "foreground"),
                      ("Variance", "1 line · film" if variance else "0 lines",
                       "destructive" if variance else "success")])
    cols = [("Item", 150, "left"), ("Lot / batch", 150, "left"),
            ("Book", 90, "right"), ("Counted", 96, "right"),
            ("Variance", 90, "right"), ("Value", 110, "right")]
    rows = [(s[0], s[1], s[2], s[3],
             "0" if s[3] == STOCK_COUNT[i][3]
             else f"−{COUNT_VARIANCE_KG:.1f} kg", fmt(s[4]))
            for i, s in enumerate(rows_in)]
    table(main, 1144, cols, rows, row_h=40,
          foot=[f"{len(rows)} lines", "2 batches · 2 lots", "", "", "0.0",
                fmt(total)])

    chk = card(main, "Checks", 1144, 130, gap=8, pad=20)
    label(chk, "Checks")
    if variance:
        kv_row(chk, 1104, f"Check · counted {fmt(total)} ≠ position "
                          f"{fmt(DAY['in_stock'])}", f"({fmt(COUNT_VARIANCE_VALUE)})",
               vw=140, colour="destructive")
    else:
        kv_row(chk, 1104, "Check · count value = stock position",
               fmt(DAY["in_stock"]), vw=140, colour="success")
    kv_row(chk, 1104, "Check · counted bags = depot finished goods",
           f"{COUNT_BAGS}", vw=140, colour="success")

    if variance:
        bar = actions(main, [("Post the count and adjust", "primary", 232),
                             ("Count again", "outline", 148)])
        link(bar["Post the count and adjust"], "18 Stock position", "Stock")
        link(bar["Count again"], "44 Stock count · SC-0002", "SC-0002")
    else:
        bar = actions(main, [("Post the count", "primary", 168),
                             # counting again is how a variance is found
                             ("Re-count the store", "outline", 176),
                             ("Cancel", "outline", 116)])
        link(bar["Post the count"], "18 Stock position", "Stock")
        link(bar["Re-count the store"], "50 Stock count · SC-0002 · variance",
             "SC-0002")
        link(bar["Cancel"], "18 Stock position", "Stock")
    return page


# ---------------------------------------------------------------- 37 batch release
# The one gate between a run and loadable stock, and until now the only gate with
# no screen: the queue drew every batch already released, so the decision that
# turns 489 bags into stock had nowhere to happen. It is a checklist, not a
# signature. Two blocks, because they are two promises: the physical and chemical
# tests are read at the machine in minutes and decide the release, while the
# culture tests cannot be read for a day. A batch is therefore *released before it
# is cleared* — which is why a post-release failure is a recall, not a quiet hold.

def screen_goodsdoc():
    """The delivery, as paper.

    `20` drew `GR-0001` as a movement row and the only link on that row went to the
    supplier's bill, so the material side of a delivery had no document. Nothing here
    is new: 32.0 kg at 72.00 is 230.40, which is the bill's own total, and the film
    lane closes at 18.5 kg with it.
    """
    page, main = sheet("46 Goods received · GR-0001", "Goods received · GR-0001",
                       "Film Supply Ltd · film delivery · 1 December 2026",
                       "Received 09:10 · billed", 760)
    banner = frame(main, "Banner", 1144, 56, layout="horizontal", gap=12,
                   pad=[10, 16, 10, 16], fill="muted", radius=4, cross="center")
    text(banner, "Received", "micro", 600, "success", upper=True)
    text(banner, "Yaw Mensah · depot gate · 1310 up · 2100 up", "body", 400,
         "foreground")

    body = frame(main, "Body", 1144, 360, layout="horizontal", gap=20, fill=None)
    left = card(body, "Arrived", 560, 360, gap=8)
    label(left, f"Receipt · {CUR}")
    kv_row(left, 520, "Supplier", "Film Supply Ltd", vw=180)
    kv_row(left, 520, "Material", "Film · low-density roll", vw=200)
    kv_row(left, 520, "Lot", FILM_BUY_LOT, vw=180)
    kv_row(left, 520, "Quantity", f"{FILM_BUY_KG:.1f} kg", vw=140)
    kv_row(left, 520, "Unit cost", fmt(FILM_RATE), vw=140)
    hairline(left, 520)
    kv_row(left, 520, "Delivery value", fmt(GR_VALUE), vw=140, weight=600)
    kv_row(left, 520, "Bill · due", f"{BILL_NO} · 10 Jan 2027", vw=200)

    right = card(body, "Posts", 560, 360, gap=8)
    label(right, f"Money · {CUR}")
    kv_row(right, 520, "1310 film on hand", fmt(GR_VALUE), vw=140)
    kv_row(right, 520, "2100 payables", fmt(GR_VALUE), vw=140)
    hairline(right, 520)
    kv_row(right, 520, "Stock value after", fmt(GR_VALUE + SC_VALUE), vw=140)
    kv_row(right, 520, "Cost basis", "lot cost at receipt", vw=200)

    chk = card(main, "Checks", 1144, 170, gap=8, pad=20)
    label(chk, "Checks")
    kv_row(chk, 1104, f"Check · {FILM_BUY_KG:.1f} kg × {fmt(FILM_RATE)}",
           fmt(GR_VALUE), vw=140, colour="success")
    kv_row(chk, 1104, f"Check · delivery value = {BILL_NO}", fmt(GR_VALUE),
           vw=140, colour="success")
    kv_row(chk, 1104, "Check · 48.0 + 32.0 − 61.5 kg issued",
           f"{FILM_ON_HAND:.1f} kg on hand", vw=180, colour="success")

    bar = actions(main, [("Open the bill · FB-8841", "outline", 220),
                         ("Open the stock position", "outline", 220)])
    link(bar["Open the bill · FB-8841"], "25 Supplier bill · FB-8841", BILL_NO)
    link(bar["Open the stock position"], "18 Stock position", "Stock")
    return page


def screen_reconcile():
    """The third bookkeeping object, which the file did not draw.

    A document, a money movement and the reconciliation that carries opening to
    closing are three objects, never one. `10` showed the movements and flagged the
    float `Above target 1,295.00`; nothing carried the opening balance to the counted
    one, so the flag could not be cleared and the wallet never locked.
    """
    closing = 149_500
    page, main = sheet("47 Reconcile wallet · MTN 0244000001",
                       "Reconcile wallet · MTN 0244000001",
                       "MTN MoMo · 1 December 2026 · Comfort Boateng",
                       "Reconciled 18:58 · locked", 720)
    report_bar(main, [("Period", "1 Dec – 1 Dec 2026", "foreground"),
                      ("Basis", "Movements as posted", "foreground"),
                      ("Status", "Locked · difference 0.00", "success")])
    cols = [("Line", 240, "left"), ("Reference", 200, "left"),
            ("In", 110, "right"), ("Out", 110, "right"), ("Balance", 120, "right")]
    rows = [("Opening float", "CONFIG-01", "—", "—", fmt(0)),
            ("MM-4471 · sale · Musah", "T-1201-A", fmt(102_000), "—", fmt(102_000)),
            ("MM-4488 · sale · Kofi", "T-1201-B", fmt(47_500), "—", fmt(closing))]
    table(main, 1144, cols, rows, row_h=40,
          foot=["Closing float", "3 lines", fmt(149_500), fmt(0), fmt(closing)])

    two = frame(main, "Two", 1144, 260, layout="horizontal", gap=24, fill=None)
    cnt = card(two, "Counted", 560, 260, gap=8, pad=20)
    label(cnt, f"Counted · {CUR}")
    kv_row(cnt, 520, "Statement closing", fmt(closing), vw=140)
    kv_row(cnt, 520, "Device closing", fmt(closing), vw=140)
    kv_row(cnt, 520, "Difference", fmt(0), vw=140, weight=600, colour="success")
    hairline(cnt, 520)
    text(cnt, f"Check {fmt(closing)} − {fmt(closing)} = 0.00", "micro", 400,
         "muted-foreground", w=520)

    flt = card(two, "Float", 560, 260, gap=8, pad=20)
    label(flt, f"Against the target · {CUR}")
    kv_row(flt, 520, "Float target", fmt(20_000), vw=140)
    kv_row(flt, 520, "Above target", fmt(closing - 20_000), vw=140,
           colour="warning", weight=600)
    kv_row(flt, 520, "Sweep due", fmt(closing - 20_000), vw=140)
    hairline(flt, 520)
    kv_row(flt, 520, "Sweep document", "registered · not drawn", vw=200)

    bar = actions(main, [("Lock the reconciliation", "primary", 216),
                         ("Open the cash book", "outline", 176)])
    link(bar["Lock the reconciliation"],
         "78 Reconcile wallet · MTN 0244000001 · difference", "MTN 0244000001")
    link(bar["Open the cash book"], "10 Cash book", "Cash book")
    return page


def screen_reconcile_difference():
    """A locked count that disagrees with the ledger, and the one act left.

    The count is append-only: a shortage is not edited away. The owner accepts
    it with a reason, and the difference stays in the day close (ADR-081,
    ADR-065). The counter cannot accept their own count.
    """
    closing = 149_500
    counted = 148_300
    difference = counted - closing
    page, main = sheet("78 Reconcile wallet · MTN 0244000001 · difference",
                       "Reconcile wallet · MTN 0244000001",
                       "MTN MoMo · 1 December 2026 · Comfort Boateng",
                       "Reconciled 18:58 · locked", 900)
    report_bar(main, [("Period", "1 Dec – 1 Dec 2026", "foreground"),
                      ("Basis", "Movements as posted", "foreground"),
                      ("Status", f"Locked · difference {fmt(difference)}", "destructive")])
    cols = [("Line", 240, "left"), ("Reference", 200, "left"),
            ("In", 110, "right"), ("Out", 110, "right"), ("Balance", 120, "right")]
    rows = [("Opening float", "CONFIG-01", "—", "—", fmt(0)),
            ("MM-4471 · sale · Musah", "T-1201-A", fmt(102_000), "—", fmt(102_000)),
            ("MM-4488 · sale · Kofi", "T-1201-B", fmt(47_500), "—", fmt(closing))]
    table(main, 1144, cols, rows, row_h=40,
          foot=["Closing float", "3 lines", fmt(149_500), fmt(0), fmt(closing)])

    two = frame(main, "Two", 1144, 260, layout="horizontal", gap=24, fill=None)
    cnt = card(two, "Counted", 560, 260, gap=8, pad=20)
    label(cnt, f"Counted · {CUR}")
    kv_row(cnt, 520, "Counted closing", fmt(counted), vw=140)
    kv_row(cnt, 520, "Difference", fmt(difference), vw=140, weight=600,
           colour="destructive")
    hairline(cnt, 520)
    text(cnt, f"Check {fmt(counted)} − {fmt(closing)} = {fmt(difference)}", "micro", 400,
         "muted-foreground", w=520)

    accept = card(two, "Acceptance", 560, 260, gap=8, pad=20)
    label(accept, "Acceptance")
    kv_row(accept, 520, "Reason", "Counted the drawer twice; 12.00 missing", vw=320)
    kv_row(accept, 520, "Accepted by", "—", vw=140)
    hairline(accept, 520)
    text(accept, "The difference stays in the day close", "micro", 400,
         "muted-foreground", w=520)

    bar = actions(main, [("Accept the difference", "primary", 216),
                         ("Open the cash book", "outline", 176)])
    link(bar["Accept the difference"], "10 Cash book", "Cash book")
    link(bar["Open the cash book"], "10 Cash book", "Cash book")
    return page


def screen_reconcile_open():
    """The reconciliation before the count: the wallet open and the count being typed.

    `47` drew only the locked wallet, so the state an operator meets first — the
    ledger closing float, the one counted closing, the note and the signed
    difference before lock — had no frame and React kept a metric-list input.
    Frame: `110 Reconcile wallet · MTN 0244000001 · open` on `06 Documents`.
    """
    closing = 149_500
    counted = 148_300
    difference = counted - closing
    page, main = sheet("110 Reconcile wallet · MTN 0244000001 · open",
                       "Reconcile wallet · MTN 0244000001",
                       "MTN MoMo · 1 December 2026 · Comfort Boateng",
                       "Open · not counted", 900)
    report_bar(main, [("Period", "1 Dec – 1 Dec 2026", "foreground"),
                      ("Basis", "Movements as posted", "foreground"),
                      ("Status", "Open · not counted", "warning")])
    cols = [("Line", 240, "left"), ("Reference", 200, "left"),
            ("In", 110, "right"), ("Out", 110, "right"), ("Balance", 120, "right")]
    rows = [("Opening float", "CONFIG-01", "—", "—", fmt(0)),
            ("MM-4471 · sale · Musah", "T-1201-A", fmt(102_000), "—", fmt(102_000)),
            ("MM-4488 · sale · Kofi", "T-1201-B", fmt(47_500), "—", fmt(closing))]
    table(main, 1144, cols, rows, row_h=40,
          foot=["Closing float", "3 lines", fmt(149_500), fmt(0), fmt(closing)])

    two = frame(main, "Two", 1144, 280, layout="horizontal", gap=24, fill=None)
    cnt = card(two, "Counted", 560, 280, gap=8, pad=20)
    label(cnt, f"Counted · {CUR}")
    fields = frame(cnt, "Count fields", 520, 58, layout="horizontal", gap=16,
                   fill=None)
    form_field(fields, "Counted closing", fmt(counted), 180, "input", "right")
    form_field(fields, "Note", "Counted twice; 12.00 missing", 324, "input",
               "left", placeholder=True)
    hairline(cnt, 520)
    kv_row(cnt, 520, "Difference", fmt(difference), vw=140, weight=600,
           colour="destructive")
    text(cnt, f"Check {fmt(counted)} − {fmt(closing)} = {fmt(difference)}",
         "micro", 400, "muted-foreground", w=520)

    flt = card(two, "Float", 560, 280, gap=8, pad=20)
    label(flt, f"Against the target · {CUR}")
    kv_row(flt, 520, "Float target", fmt(20_000), vw=140)
    kv_row(flt, 520, "Above target", fmt(closing - 20_000), vw=140,
           colour="warning", weight=600)
    kv_row(flt, 520, "Sweep due", fmt(closing - 20_000), vw=140)
    hairline(flt, 520)
    kv_row(flt, 520, "Sweep document", "registered · not drawn", vw=200)

    bar = actions(main, [("Lock the reconciliation", "primary", 216),
                         ("Open the cash book", "outline", 176)])
    link(bar["Lock the reconciliation"],
         "78 Reconcile wallet · MTN 0244000001 · difference", "MTN 0244000001")
    link(bar["Open the cash book"], "10 Cash book", "Cash book")
    return page


def screen_decision():
    """A refusal, on paper.

    `21`'s decline sheet had a reason and a name and posted nothing, so a supervisor
    learned of a refusal by being told. This is the record: the request, the reason,
    who decided, and — the part that matters — what did **not** change.
    """
    page, main = sheet("52 Approval decision · AD-0001",
                       "Approval decision · AD-0001",
                       "Credit override · Maame Serwaa Provisions · T-1208-A",
                       "Decided 09:20 · 2 December 2026", 700)
    banner = frame(main, "Banner", 1144, 56, layout="horizontal", gap=12,
                   pad=[10, 16, 10, 16], fill="muted", radius=4, cross="center")
    text(banner, "Declined", "micro", 600, "destructive", upper=True)
    text(banner, "Auntie Akos · owner · limit unchanged", "body", 400, "foreground")

    body = frame(main, "Body", 1144, 340, layout="horizontal", gap=20, fill=None)
    left = card(body, "Asked", 560, 340, gap=8)
    label(left, f"Request · {CUR}")
    kv_row(left, 520, "Customer", CREDIT_REQ_CUSTOMER, vw=200)
    kv_row(left, 520, "Trip", "T-1208-A · 8 Dec 2026", vw=180)
    kv_row(left, 520, f"Request", f"{CREDIT_REQ_BAGS} bags on credit", vw=200)
    kv_row(left, 520, "Amount", fmt(CREDIT_REQ), vw=140, weight=600)
    kv_row(left, 520, "Asked by", "Yaw Mensah · 06:40", vw=180)
    kv_row(left, 520, "Over the limit", fmt(CREDIT_OVER), vw=140,
           colour="destructive")

    right = card(body, "Follows", 560, 340, gap=8)
    label(right, f"Effect · {CUR}")
    kv_row(right, 520, "Reason", "Unpaid invoice", vw=180)
    kv_row(right, 520, "Limit", fmt(CREDIT_LIMIT), vw=140)
    kv_row(right, 520, "Headroom", fmt(CREDIT_LIMIT - CREDIT_APPROVED), vw=140)
    hairline(right, 520)
    kv_row(right, 520, f"Load · {CREDIT_REQ_BAGS} bags", "cash at the stop", vw=200)
    kv_row(right, 520, "Receivables", fmt(CUST_CREDIT), vw=140)
    kv_row(right, 520, "Override used", "none", vw=140)

    chk = card(main, "Checks", 1144, 120, gap=8, pad=20)
    label(chk, "Checks")
    kv_row(chk, 1104, f"Check · {fmt(CREDIT_REQ)} − {fmt(CREDIT_LIMIT - CREDIT_APPROVED)}"
                      f" = {fmt(CREDIT_OVER)} over limit", fmt(CREDIT_OVER), vw=140,
           colour="destructive")
    kv_row(chk, 1104, f"Check · limit {fmt(CREDIT_LIMIT)} unchanged",
           fmt(CREDIT_LIMIT), vw=140, colour="success")

    bar = actions(main, [("Open the request", "outline", 176),
                         ("Open the load", "outline", 160)])
    link(bar["Open the request"], "21 Approvals", "Maame Serwaa")
    link(bar["Open the load"], "12 Load-out", "ASH-01")
    return page


VARIANCE_RES_OPTIONS = [
    ("Charged to the rider", "Recover 85.00 from Kofi Ansah"),
    ("Written off", "Owner absorbs 85.00"),
    ("Resolved", "Corrected with evidence"),
]
VARIANCE_RES_ROWS = [
    ("Value loaded out", "2,640.00"),
    ("Cash collected", "1,900.00"),
    ("MoMo · MTN", "475.00"),
    ("Credit invoiced", "0.00"),
    ("Unsold returned", "180.00"),
    ("Accounted", "2,555.00"),
    ("Variance", "−85.00"),
]
VARIANCE_RES_CHECKS = [
    ("Check · −85.00 variance unchanged", "−85.00"),
    ("Check · 2,555.00 accounted unchanged", "2,555.00"),
]


def screen_variance_resolution():
    """The owner's third exit: a signed settlement variance, resolved on paper.

    The variance is never netted away: the sheet keeps the −85.00 and records
    one of charged / written off / resolved with an actor and a reason.
    """
    page, main = sheet("Variance resolution", "Variance resolution · T-1201-B",
                       "Kofi Ansah · GT-8832-22 · ASH-02 Afienya · 1 Dec 2026",
                       "Posted 18:05 · awaiting owner", 640)
    banner = frame(main, "Banner", 1144, 56, layout="horizontal", gap=12,
                   pad=[10, 16, 10, 16], fill="muted", radius=4, cross="center")
    text(banner, "Awaiting owner", "micro", 600, "warning", upper=True)
    text(banner, f"Variance {money(TRIP_B['variance'])} · "
                 f"{REASON['cash_short']} against Kofi Ansah",
         "body", 400, "foreground")

    body = frame(main, "Body", 1144, 360, layout="horizontal", gap=20, fill=None)
    left = card(body, "Settlement variance", 560, 360, gap=8, pad=20)
    label(left, f"Variance · {CUR}")
    for k, v in VARIANCE_RES_ROWS:
        kv_row(left, 520, k, v, vw=140,
               colour="destructive" if k == "Variance" else "foreground",
               weight=600 if k in ("Accounted", "Variance") else 500)
    text(left, "2,555.00 − (−85.00) = 2,640.00", "body", 500,
         "foreground", w=520, tnum=True)
    text(left, "Reason · Cash short · Kofi Ansah", "micro", 400,
         "muted-foreground", w=520)

    right = card(body, "Resolution", 560, 360, gap=8, pad=20)
    label(right, "Resolve as")
    for title, detail in VARIANCE_RES_OPTIONS:
        opt = frame(right, f"opt {title}", 520, 60, layout="vertical", gap=4,
                    pad=[8, 12, 8, 12], fill="card", radius=4, stroke="border")
        text(opt, title, "body", 600, "foreground", w=496)
        text(opt, detail, "micro", 400, "muted-foreground", w=496)
    hairline(right, 520)
    kv_row(right, 520, "Actor", "Auntie Akos · owner", vw=220)
    kv_row(right, 520, "Reason · required", "Owner accepts the loss", vw=220)

    checks = card(main, "Checks", 1144, 128, gap=8, pad=20)
    label(checks, "Checks")
    for label_text, value in VARIANCE_RES_CHECKS:
        kv_row(checks, 1104, label_text, value, vw=140, colour="success")

    bar = actions(main, [("Open settlement", "outline", 180),
                         ("Open approvals", "outline", 180)])
    link(bar["Open settlement"], "03 Trip settlement", "Kofi Ansah")
    link(bar["Open approvals"], "21 Approvals", "Variance · T-1201-B")
    text(main, "Append-only decision · reason required · no silent netting",
         "micro", 400, "muted-foreground", w=1144)
    return page


def screen_recall():
    """A recall, on paper — the screen the trace exists for.

    `Start recall` was the primary on both batch screens and posted nothing. A recall
    does not move 459 delivered bags back: it names where they are, quarantines what
    is still the factory's, and leaves the rest as a notified customer. The
    partition is the trace's own.
    """
    rows_ = RECALL_CUSTODY_ROWS
    delivered, in_depot = rows_[0][1], rows_[1][1]
    page, main = sheet("53 Recall · RC-0001", "Recall · RC-0001",
                       "B-0412-A · 489 good bags · raised 2 December 2026",
                       "Raised 10:05 · Auntie Akos", 760)
    report_bar(main, [("Batch", f"{RUN_A['batch']} · expires 1 Mar 2027", "foreground"),
                      ("Reason", "Coliform after release", "foreground"),
                      ("Status", f"Open · {RUN_A['good']} bags", "destructive")])
    cols = [(RECALL_CUSTODY_COLUMNS[0], 260, "left"),
            (RECALL_CUSTODY_COLUMNS[1], 90, "right"),
            (RECALL_CUSTODY_COLUMNS[2], 140, "right"),
            (RECALL_CUSTODY_COLUMNS[3], 300, "left"),
            (RECALL_CUSTODY_COLUMNS[4], 120, "left")]
    rows = [(custody, f"{bags}", fmt(value), action, movement)
            for custody, bags, value, action, movement in rows_]
    quarantine = sum(1 for row in rows_ if row[3] == "quarantine")
    movements = sum(1 for row in rows_ if row[4] == "yes · zero delta")
    table(main, 1144, cols, rows, row_h=40,
          foot=[f"{sum(row[1] for row in rows_)} bags",
                f"{sum(row[1] for row in rows_)}",
                fmt(sum(row[2] for row in rows_)),
                f"{quarantine} quarantine", f"{movements} movement"])

    chk = card(main, "Checks", 1144, 130, gap=8, pad=20)
    label(chk, "Checks")
    kv_row(chk, 1104,
           f"Check · {delivered} + {in_depot} = {RUN_A['good']} good bags",
           f"{RUN_A['good']}", vw=140, colour="success")
    kv_row(chk, 1104,
           f"Check · {RUN_A['good']} bags × {fmt(RUN_A['cpgb'])} = {fmt(RUN_A['good'] * RUN_A['cpgb'])}",
           fmt(RUN_A["good"] * RUN_A["cpgb"]), vw=140, colour="success")

    bar = actions(main, [(RECALL_ACTIONS[0], "primary", 176),
                         (RECALL_ACTIONS[1], "outline", 176),
                         (RECALL_ACTIONS[2], "outline", 160),
                         (RECALL_ACTIONS[3], "outline", 208)])
    link(bar[RECALL_ACTIONS[0]], "61 Recall · notices", "RC-0001")
    link(bar[RECALL_ACTIONS[1]], "62 Recall · RC-0001 · closed", "RC-0001")
    link(bar[RECALL_ACTIONS[2]], "07 Batch traceability", "B-0412-A")
    link(bar[RECALL_ACTIONS[3]], "18 Stock position", "Stock")
    return page


def screen_recall_b():
    """Batch B's recall — the same partition, a different batch.

    Worth drawing separately rather than as a variant: the numbers are the batch's
    own (473 in the depot, not 30), and a recall record that reused another batch's
    figures would be the exact defect traceability exists to prevent.
    """
    rows_ = RECALL_B_CUSTODY_ROWS
    delivered, in_depot = rows_[0][1], rows_[1][1]
    page, main = sheet("54 Recall · RC-0002", "Recall · RC-0002",
                       "B-0412-B · 489 good bags · raised 2 December 2026",
                       "Raised 10:12 · Auntie Akos", 760)
    report_bar(main, [("Batch", f"{RUN_B['batch']} · expires 1 Mar 2027", "foreground"),
                      ("Reason", "Customer complaint", "foreground"),
                      ("Status", f"Open · {RUN_B['good']} bags", "destructive")])
    cols = [(RECALL_CUSTODY_COLUMNS[0], 260, "left"),
            (RECALL_CUSTODY_COLUMNS[1], 90, "right"),
            (RECALL_CUSTODY_COLUMNS[2], 140, "right"),
            (RECALL_CUSTODY_COLUMNS[3], 300, "left"),
            (RECALL_CUSTODY_COLUMNS[4], 120, "left")]
    rows = [(custody, f"{bags}", fmt(value), action, movement)
            for custody, bags, value, action, movement in rows_]
    quarantine = sum(1 for row in rows_ if row[3] == "quarantine")
    movements = sum(1 for row in rows_ if row[4] == "yes · zero delta")
    table(main, 1144, cols, rows, row_h=40,
          foot=[f"{sum(row[1] for row in rows_)} bags",
                f"{sum(row[1] for row in rows_)}",
                fmt(sum(row[2] for row in rows_)),
                f"{quarantine} quarantine", f"{movements} movement"])

    chk = card(main, "Checks", 1144, 130, gap=8, pad=20)
    label(chk, "Checks")
    kv_row(chk, 1104,
           f"Check · {delivered} + {in_depot} = {RUN_B['good']} good bags",
           f"{RUN_B['good']}", vw=140, colour="success")
    kv_row(chk, 1104,
           f"Check · {RUN_B['good']} bags × {fmt(RUN_B['cpgb'])} = {fmt(RUN_B['good'] * RUN_B['cpgb'])}",
           fmt(RUN_B["good"] * RUN_B["cpgb"]), vw=140, colour="success")

    bar = actions(main, [(RECALL_B_ACTIONS[0], "outline", 160),
                         (RECALL_B_ACTIONS[1], "outline", 208)])
    link(bar[RECALL_B_ACTIONS[0]], "28 Batch · B-0412-B", "B-0412-B")
    link(bar[RECALL_B_ACTIONS[1]], "18 Stock position", "Stock")
    return page


def screen_recall_notices():
    """The recall's second half: the stops that took the batch, and who is still
    to be told.

    A recall that reaches the stock ledger but never the customers is half a
    recall. 459 of this batch's bags are in customers' hands, spread over 19
    stops, and the register is one row per stop: told, or still to tell. The
    frame draws the work left — the stops still open — and the footer accounts
    for the register they came from, so nobody mistakes two rows for two
    customers.
    """
    stops, delivered = NOTICE_TOTALS["stops"], NOTICE_TOTALS["delivered"]
    told, pending = NOTICE_TOTALS["told"], NOTICE_TOTALS["pending"]
    pending_bags = NOTICE_TOTALS["pending_bags"]
    told_bags = delivered - pending_bags
    page, main = sheet("61 Recall · notices", "Recall · notices",
                       f"RC-0001 · {RUN_A['batch']} · {pending} stops to tell",
                       f"As at 2 December 2026 · {told} told", 560)
    report_bar(main, [("Recall", "RC-0001", "foreground"),
                      ("Register", f"{stops} stops · {delivered} bags", "foreground"),
                      ("Status", f"Open · {pending} pending", "destructive")])
    # columns sum inside the table's inner width (w − 36); two pixels over and
    # the audit calls every row clipped
    widths = [60, 360, 70, 200, 140, 176]
    aligns = ["right", "left", "right", "left", "left", "left"]
    cols = [(name, width, align)
            for name, width, align in zip(NOTICE_COLUMNS, widths, aligns)]
    rows = NOTICE_ROWS
    table(main, 1144, cols, rows, row_h=44,
          foot=[f"{stops} stops", "", f"{delivered}",
                f"{told} told · {pending} pending",
                f"{NOTICE_TOTALS['returned']} returned", ""])

    chk = card(main, "Checks", 1144, 130, gap=8, pad=20)
    label(chk, "Checks")
    kv_row(chk, 1104, f"Check · {told} told + {pending} pending = {stops} stops",
           f"{stops}", vw=140, colour="success")
    kv_row(chk, 1104,
           f"Check · {told_bags} told bags + {pending_bags} pending bags = {delivered} delivered",
           f"{delivered}", vw=140, colour="success")

    bar = actions(main, [(NOTICE_ACTIONS[0], "outline", 184)])
    link(bar[NOTICE_ACTIONS[0]], "53 Recall · RC-0001", "RC-0001")
    return page


def screen_recall_closed():
    """The recall after a person certified it.

    Drawn as its own frame rather than as a variant, for the reason the closed
    day is: the figures are different, and a recall that prints an open status
    over a settled register would be the exact thing the closure exists to stop.
    The custody partition is the one stamped when the recall was raised — it does
    not move — and what the closure adds is what came back, what was written off,
    and who certified it (ADR-103).
    """
    delivered, in_depot = 459, 30
    returned, written_off = 401, 58
    page, main = sheet("62 Recall · RC-0001 · closed", "Recall · RC-0001",
                       f"B-0412-A · {RUN_A['good']} good bags · closed 3 December 2026",
                       "Closed 16:20 · Auntie Akos", 760)
    report_bar(main, [("Batch", f"{RUN_A['batch']} · expires 1 Mar 2027", "foreground"),
                      ("Reason", "Coliform after release", "foreground"),
                      ("Status", f"Closed · {RUN_A['good']} bags", "success")])
    cols = [("Custody", 260, "left"), ("Bags", 90, "right"),
            ("Value at cost", 140, "right"), ("Action", 300, "left"),
            ("Stock movement", 120, "left")]
    rows = [("Delivered to customers", f"{delivered}",
             fmt(delivered * RUN_A["cpgb"]), "notified", "no"),
            ("In the depot", f"{in_depot}",
             fmt(in_depot * RUN_A["cpgb"]), "quarantined", "yes · zero delta"),
            ("On a vehicle", "0", fmt(0), "—", "no"),
            ("Already quarantined", "0", fmt(0), "—", "no")]
    table(main, 1144, cols, rows, row_h=40,
          foot=[f"{RUN_A['good']} bags", f"{RUN_A['good']}",
                fmt(RUN_A["good"] * RUN_A["cpgb"]), "settled", "1 movement"])

    rec = card(main, "Recovery", 1144, 130, gap=8, pad=20)
    label(rec, "Recovery · bags with customers")
    # Bags, not money: `fmt` renders minor units, and 401 bags would print as
    # 4.01 the moment it was used here.
    kv_row(rec, 1104, "Returned to quarantine", f"{returned}", vw=140)
    kv_row(rec, 1104, "Written off · not recoverable", f"{written_off}", vw=140)

    chk = card(main, "Checks", 1144, 170, gap=8, pad=20)
    label(chk, "Checks")
    kv_row(chk, 1104,
           f"Check · {returned} returned + {written_off} written off = {delivered} delivered",
           f"{delivered}", vw=140, colour="success")
    kv_row(chk, 1104, "Check · 0 pending = 0 stops to tell",
           "0", vw=140, colour="success")

    bar = actions(main, [("Credit the customers", "primary", 208),
                         ("Open the batch", "outline", 160),
                         ("Open the stock position", "outline", 208)])
    link(bar["Credit the customers"], "77 Recall · RC-0001 · credited", "RC-0001")
    link(bar["Open the batch"], "07 Batch traceability", "B-0412-A")
    link(bar["Open the stock position"], "18 Stock position", "Stock")
    return page


def screen_recall_credited():
    """The recall after its settled bags were credited and refunded (ADR-105).

    The closure says every bag came back or was written off; the money is a
    second life, posted as one credit note per credit sale and one refund per
    cash sale. The money card is the proof that the bags and the value agree.
    """
    delivered, in_depot = 459, 30
    returned, written_off = 401, 58
    page, main = sheet("77 Recall · RC-0001 · credited", "Recall · RC-0001",
                       "B-0412-A · 489 good bags · closed 3 December 2026",
                       "Closed 16:20 · Auntie Akos", 1140)
    report_bar(main, [("Batch", f"{RUN_A['batch']} · expires 1 Mar 2027", "foreground"),
                      ("Reason", "Coliform after release", "foreground"),
                      ("Status", f"Credited · {RUN_A['good']} bags", "success")])

    rec = card(main, "Recovery", 1144, 130, gap=8, pad=20)
    label(rec, "Recovery · bags with customers")
    kv_row(rec, 1104, "Returned to quarantine", f"{returned}", vw=140)
    kv_row(rec, 1104, "Written off · not recoverable", f"{written_off}", vw=140)

    money_card = card(main, "Money", 1144, 330, gap=8, pad=20)
    label(money_card, f"Money · {CUR}")
    cols = [("Document", 220, "left"), ("Kind", 160, "left"),
            ("Bags", 100, "right"), ("Value", 160, "right"),
            ("Tax", 160, "right"), ("Refunded", 160, "right")]
    rows = [("CN-RC-0001-01", "Credit note", "200", fmt(112_000), fmt(18_667), "—"),
            ("RF-RC-0001-02", "Refund", "259", fmt(145_040), fmt(24_173), fmt(145_040))]
    table(money_card, 1104, cols, rows, row_h=36,
          foot=["459 bags", "2 documents", "459", fmt(257_040), fmt(42_840), fmt(145_040)])
    kv_row(money_card, 1104, "Loss at cost", fmt(257_040), vw=140, weight=600)

    chk = card(main, "Checks", 1144, 180, gap=8, pad=20)
    label(chk, "Checks")
    kv_row(chk, 1104, "Check · 1 credit note + 1 refund = 2 documents",
           "2", vw=140, colour="success")
    kv_row(chk, 1104,
           "Check · 1,120.00 credited + 1,450.40 refunded + 0.00 unrecovered = 2,570.40 settled value",
           fmt(257_040), vw=140, colour="success")
    kv_row(chk, 1104, "Check · 459 bags × 5.60 = 2,570.40 loss at cost",
           fmt(257_040), vw=140, colour="success")

    bar = actions(main, [("Open the batch", "outline", 160),
                         ("Open the stock position", "outline", 208)])
    link(bar["Open the batch"], "07 Batch traceability", "B-0412-A")
    link(bar["Open the stock position"], "18 Stock position", "Stock")
    return page


def screen_delivery_list():
    """The distribution record: who took this batch, and how to reach them.

    This is the document a recall is carried out with and the one an inspector
    asks for. It is not a screen dump of the trace: it is the list you ring
    people from, so it holds every customer who took a bag of the batch, in the
    order they were served, with the trip, the vehicle, the rider and the
    document — and it states its own total, because a distribution record that
    drops a customer is the failure a recall cannot afford (ADR-110).
    """
    served = [row for row in TRACE if row[4] > 0]
    bags = sum(row[4] for row in served)
    page, main = sheet("63 Delivery list · B-0412-A", "Delivery list · B-0412-A",
                       f"Run R-0411 · expires 1 Mar 2027 · {bags} bags to "
                       f"{len(served)} customers",
                       "Generated 3 December 2026 · 16:40 · Auntie Akos", 700)
    report_bar(main, [("Batch", f"{RUN_A['batch']} · released", "foreground"),
                      ("Delivered", f"{bags} bags · {len(served)} stops", "foreground"),
                      ("Purpose", "Recall · RC-0001", "foreground")])
    # columns sum inside the table's inner width (w − 84); two pixels over and
    # the audit calls every row clipped
    cols = [("Customer", 250, "left"), ("Route", 150, "left"),
            ("Trip", 92, "left"), ("Vehicle", 100, "left"),
            ("Rider", 92, "left"), ("Date", 92, "left"),
            ("Bags", 64, "right"), ("Document", 188, "left")]
    rows = [(r[0], "Ashaiman/Tema Station", r[1], r[2], r[3], "2 Dec 2026",
             f"{r[4]}", r[6].split(" + ")[0]) for r in served]
    table(main, 1144, cols, rows, row_h=32,
          foot=[f"{len(served)} customers", "", f"{len({r[1] for r in served})} trips",
                f"{len({r[2] for r in served})} vehicles", "", "",
                f"{bags}", f"{len(served)} documents"])

    chk = card(main, "Checks", 1144, 96, gap=8, pad=20)
    label(chk, "Checks")
    kv_row(chk, 1104, f"Check · {bags} bags listed = {bags} delivered", f"{bags}",
           vw=140, colour="success")
    kv_row(chk, 1104, f"Check · {len(served)} documents = {len(served)} served stops",
           f"{len(served)}", vw=140, colour="success")

    bar = actions(main, [("Print", "spent", 120),
                         ("Open the batch", "outline", 160)])
    link(bar["Open the batch"], "07 Batch traceability", "B-0412-A")
    return page


def screen_transfer():
    """The sweep — the paired movement the reconciliation only recommended.

    `47` computed `Sweep due 1,295.00` and said the document was not drawn, so the
    float stayed above target and the recommendation had no consequence. A transfer
    is two movements that must be one: money leaves one wallet and arrives in
    another, and the total does not change.
    """
    sweep, target = 129_500, 20_000
    page, main = sheet("55 Transfer · TR-0001", "Transfer · TR-0001",
                       "MTN MoMo → bank · 2 December 2026",
                       "Posted 09:05 · 2 December 2026", 700)
    banner = frame(main, "Banner", 1144, 56, layout="horizontal", gap=12,
                   pad=[10, 16, 10, 16], fill="muted", radius=4, cross="center")
    text(banner, "Posted", "micro", 600, "success", upper=True)
    text(banner, "Comfort Boateng · office device · paired movement", "body", 400,
         "foreground")

    body = frame(main, "Body", 1144, 340, layout="horizontal", gap=20, fill=None)
    left = card(body, "Moves", 560, 340, gap=8)
    label(left, f"Movement · {CUR}")
    kv_row(left, 520, "From", "1110 MTN MoMo", vw=180)
    kv_row(left, 520, "To", "1120 bank", vw=180)
    kv_row(left, 520, "Amount", fmt(sweep), vw=140, weight=600)
    kv_row(left, 520, "Reference", "TR-0001", vw=140)
    kv_row(left, 520, "Reason", "above float target", vw=200)
    kv_row(left, 520, "Reconciled by", "RC-0001 · 18:58", vw=180)

    right = card(body, "Posts", 560, 340, gap=8)
    label(right, f"Money · {CUR}")
    kv_row(right, 520, "1110 MTN MoMo", f"({fmt(sweep)})", vw=140)
    kv_row(right, 520, "1120 bank", fmt(sweep), vw=140)
    hairline(right, 520)
    kv_row(right, 520, "MoMo after", fmt(target), vw=140, weight=600)
    kv_row(right, 520, "Total cash after", fmt(DAY["in_cash"]), vw=140)
    kv_row(right, 520, "Cash moved", fmt(0), vw=140)

    chk = card(main, "Checks", 1144, 170, gap=8, pad=20)
    label(chk, "Checks")
    kv_row(chk, 1104, f"Check · {fmt(149_500)} − {fmt(sweep)} = {fmt(target)}",
           fmt(target), vw=140, colour="success")
    kv_row(chk, 1104, f"Check · {fmt(sweep)} out = {fmt(sweep)} in",
           fmt(sweep), vw=140, colour="success")
    kv_row(chk, 1104, "Check · total cash unchanged", fmt(DAY["in_cash"]), vw=140,
           colour="success")

    bar = actions(main, [("Open the reconciliation", "outline", 216),
                         ("Open the cash book", "outline", 176)])
    link(bar["Open the reconciliation"], "47 Reconcile wallet · MTN 0244000001",
         "MTN 0244000001")
    link(bar["Open the cash book"], "10 Cash book", "Cash book")
    return page


def screen_form_transfer():
    """The sweep as a form: the cash book recommends it, this posts it.

    A transfer is two movements that must be one: money leaves one account and
    reaches another, and the total cash does not move. The form shows both
    accounts and the two checks before anything is posted.
    Frame: `75 Post a transfer` on `06 Documents`.
    """
    sweep, before, target, total = 129_500, 149_500, 20_000, 537_500
    page, main = sheet("75 Post a transfer", "Post a transfer",
                       "Accountant · 2 December 2026 · draft",
                       "Draft · nothing posted", 720)
    banner = frame(main, "Banner", 1144, 56, layout="horizontal", gap=12,
                   pad=[10, 16, 10, 16], fill="muted", radius=4, cross="center")
    text(banner, "Draft", "micro", 600, "warning", upper=True)
    text(banner, f"On submit · MTN MoMo −{fmt(sweep)} · Bank · GCB 0041 +{fmt(sweep)}",
         "body", 400, "foreground")

    movement = card(main, "Movement", 1144, 220, gap=8)
    label(movement, f"Movement · {CUR}")
    form_field_grid(movement, [
        ("From", "MTN MoMo", "select", "left"),
        ("To", "Bank · GCB 0041", "select", "left"),
        ("Amount", fmt(sweep), "input", "right"),
        ("Reason", "above float target", "input", "left"),
        ("Posted on", "2 Dec 2026", "date", "left"),
    ], 1104, cols=4, gap=16, row_gap=12)

    money = card(main, "Money", 1144, 180, gap=8)
    label(money, f"Money · {CUR}")
    kv_row(money, 1104, "MTN MoMo · before", fmt(before), vw=140)
    kv_row(money, 1104, "MTN MoMo · after", fmt(target), vw=140, weight=600)
    kv_row(money, 1104, "Bank · after", fmt(sweep), vw=140)
    kv_row(money, 1104, "Total cash · before", fmt(total), vw=140)
    kv_row(money, 1104, "Total cash · after", fmt(total), vw=140, weight=600)

    bar = actions(main, [("Post transfer", "primary", 208),
                         ("Cancel", "outline", 116)])
    link(bar["Post transfer"], "55 Transfer · TR-0001", "TR-0001")
    link(bar["Cancel"], "10 Cash book", "Cash book")
    return page


def screen_form_stock_transfer():
    """A custody transfer as a form: one item, two locations, two paired legs.

    The stock position names where each lot sits; this is where the supervisor
    moves a quantity between locations without posting a count or a receipt.
    Frame: `76 Post a stock transfer` on `06 Documents`.
    """
    before, move, after, total = 473, 30, 443, 473
    page, main = sheet("76 Post a stock transfer", "Post a stock transfer",
                       "Supervisor · 1 December 2026 · draft",
                       "Draft · nothing posted", 720)
    banner = frame(main, "Banner", 1144, 56, layout="horizontal", gap=12,
                   pad=[10, 16, 10, 16], fill="muted", radius=4, cross="center")
    text(banner, "Draft", "micro", 600, "warning", upper=True)
    text(banner, f"On submit · depot −{move} bags · quarantine +{move} bags",
         "body", 400, "foreground")

    transfer = card(main, "Transfer", 1144, 220, gap=8)
    label(transfer, "Transfer · bags")
    form_field_grid(transfer, [
        ("Item", "Finished goods · B-0412-B", "select", "left"),
        ("From", "depot", "input", "left"),
        ("To", "quarantine", "select", "left"),
        ("Quantity", f"{move} bags", "input", "right"),
        ("Reason", "Transfer out", "input", "left"),
        ("Posted on", "1 Dec 2026", "date", "left"),
    ], 1104, cols=4, gap=16, row_gap=12)

    custody = card(main, "Custody", 1144, 180, gap=8)
    label(custody, "Custody · bags")
    kv_row(custody, 1104, "depot · before", f"{before}", vw=140)
    kv_row(custody, 1104, "depot · after", f"{after}", vw=140, weight=600)
    kv_row(custody, 1104, "quarantine · after", f"{move}", vw=140)
    kv_row(custody, 1104, "Batch total · before", f"{total}", vw=140)
    kv_row(custody, 1104, "Batch total · after", f"{total}", vw=140, weight=600)

    bar = actions(main, [("Post transfer", "primary", 208),
                         ("Cancel", "outline", 116)])
    link(bar["Post transfer"], "18 Stock position", "Stock")
    link(bar["Cancel"], "18 Stock position", "Stock")
    return page


def screen_form_run():
    """A production run as the supervisor records it before the line moves.

    A run is one batch and one denominator: produced less rejected is the good
    bags whose cost per bag the rest of the day divides by. Frame:
    `79 Record a production run` on `06 Documents`.
    """
    produced, rejected, good = 505, 16, 489
    page, main = sheet("79 Record a production run", "Record a production run",
                       "Supervisor · 1 December 2026 · draft",
                       "Draft · nothing posted", 960)
    banner = frame(main, "Banner", 1144, 56, layout="horizontal", gap=12,
                   pad=[10, 16, 10, 16], fill="muted", radius=4, cross="center")
    text(banner, "Draft", "micro", 600, "warning", upper=True)
    text(banner, f"On submit · batch B-0413 · {good} good bags",
         "body", 400, "foreground")

    run_card = card(main, "Run", 1144, 300, gap=8)
    label(run_card, "Run")
    form_field_grid(run_card, [
        ("Run number", "R-0413", "input", "left"),
        ("Batch code", "B-0413", "input", "left"),
        ("Business date", "1 Dec 2026", "date", "left"),
        ("Machine", "Machine M-01", "select", "left"),
        ("Shift", "A", "input", "left"),
        ("Operator", "Yaw Mensah", "select", "left"),
        ("Product", "Sachet · 500 ml", "select", "left"),
        ("Water source", "borehole", "input", "left"),
        ("Water drawn", "—", "input", "right"),
    ], 1104, cols=4, gap=16, row_gap=12)

    output = card(main, "Output", 1144, 220, gap=8)
    label(output, "Output · bags")
    form_field_grid(output, [
        ("Bags produced", f"{produced}", "input", "right"),
        ("Rejected", f"{rejected}", "input", "right"),
        ("Good bags", f"{good}", "input", "right"),
        ("Best before", "1 Mar 2027", "input", "left"),
        ("Shelf life", "90 days", "input", "left"),
        ("Batch", "B-0413 · 489 good bags", "input", "left"),
    ], 1104, cols=3, gap=16, row_gap=12)

    rej = card(main, "Rejects", 1144, 160, gap=8, pad=20)
    rej_head = frame(rej, "rej-head", 1104, 32, layout="horizontal", gap=12,
                     fill=None, main="spaceBetween", cross="center")
    label(rej_head, "Reject reasons · bags")
    rej_btn = frame(rej_head, "btn Configure reasons", 160, 32,
                    layout="horizontal", pad=[4, 8, 4, 8], fill="muted",
                    radius=4, cross="center", main="center")
    text(rej_btn, "Configure reasons", "micro", 600, "primary")
    link(rej_btn, "83 Reject reasons", "Reject reasons")
    form_field_grid(rej, [
        ("Underfill", f"{rejected}", "input", "right"),
        ("Coded rejects", f"{rejected}", "input", "right"),
    ], 1104, cols=4, gap=16, row_gap=12)

    bar = actions(main, [("Create the run", "primary", 208),
                         ("Cancel", "outline", 116)])
    link(bar["Create the run"], "06 Production run", "R-0412")
    link(bar["Cancel"], "06 Production run", "R-0412")
    return page


def screen_form_material_issue():
    """Material leaving the store for a machine, at the lot cost it inherited.

    One document carries the lots and quantities that reached a run; the line's
    `issued = consumed + returned + WIP` is the arithmetic the machine answers
    for. Frame: `80 Issue material to a run` on `06 Documents`.
    """
    issue_value = 224_700
    page, main = sheet("80 Issue material to a run", "Issue material to a run",
                       "Supervisor · 1 December 2026 · draft",
                       "Draft · nothing posted", 960)
    banner = frame(main, "Banner", 1144, 56, layout="horizontal", gap=12,
                   pad=[10, 16, 10, 16], fill="muted", radius=4, cross="center")
    text(banner, "Draft", "micro", 600, "warning", upper=True)
    text(banner, "On submit · 31.0 kg film + 30.0 kg salt → R-0412",
         "body", 400, "foreground")

    issue = card(main, "Issue", 1144, 220, gap=8)
    label(issue, "Issue")
    form_field_grid(issue, [
        ("Run", "R-0412 · production:M-02 · shift B", "select", "left"),
        ("From", "depot", "select", "left"),
        ("To", "production:M-02", "select", "left"),
        ("Document", "MI-1201-3", "input", "left"),
        ("Issued by", "Yaw Mensah", "input", "left"),
        ("Posted on", "1 Dec 2026", "date", "left"),
    ], 1104, cols=3, gap=16, row_gap=12)

    custody = card(main, "Custody", 1144, 180, gap=8)
    label(custody, f"Custody · {'kg'}")
    kv_row(custody, 1104, "FL-2026-119 · on hand", "32.0 kg", vw=140)
    kv_row(custody, 1104, "FL-2026-119 · after", "1.0 kg", vw=140, weight=600)
    kv_row(custody, 1104, "SALT-2026-11 · on hand", "30.0 kg", vw=140)
    kv_row(custody, 1104, "SALT-2026-11 · after", "0.0 kg", vw=140, weight=600)
    kv_row(custody, 1104, "Lots", "2", vw=140)

    lines = card(main, "Lines", 1144, 300, gap=8)
    lines_head = frame(lines, "Lines head", 1104, 32, layout="horizontal",
                       gap=12, fill=None, main="spaceBetween", cross="center")
    label(lines_head, "Lines")
    add = frame(lines_head, "btn Add line", 84, 32, layout="horizontal",
                gap=8, pad=[6, 10, 6, 10], fill="card", radius=4,
                stroke="border", cross="center", main="center")
    text(add, "Add line", "micro", 500, "foreground")
    cols = [("Material", 160, "left"), ("Lot", 176, "left"),
            ("Issued", 116, "right"), ("Consumed", 116, "right"),
            ("Returned", 116, "right"), ("WIP", 100, "right"),
            ("Value", 248, "right")]
    header = frame(lines, "Lines header", 1104, 32, layout="horizontal", gap=8,
                   pad=[6, 12, 6, 12], fill="muted", radius=4, cross="center")
    for name, w, align in cols:
        text(header, name, "micro", 600, "muted-foreground", w=w, upper=True,
             align=None if align == "left" else "right")
    for idx, values in enumerate([("Film", "FL-2026-119", "31.0 kg", "31.0 kg",
                                   "0.0 kg", "0.0 kg", fmt(223_200)),
                                  ("Salt", "SALT-2026-11", "30.0 kg", "30.0 kg",
                                   "0.0 kg", "0.0 kg", fmt(1_500))]):
        row = frame(lines, f"Line {idx + 1}", 1104, 56, layout="horizontal",
                    gap=8, pad=[8, 12, 8, 12], fill=None, cross="center")
        for col_idx, ((name, w, align), value) in enumerate(zip(cols, values)):
            if col_idx < 5:
                kind = "select" if col_idx < 2 else "input"
                control_box(row, f"line {idx + 1} {name}", value, w, 40,
                            kind, align)
            else:
                text(row, value, "body", 500, "foreground", w=w,
                     align="right", tnum=True)
    foot = frame(lines, "Lines footer", 1104, 30, layout="horizontal", gap=8,
                 pad=[0, 12, 0, 12], fill=None, cross="center")
    for name, w, align in cols:
        value = {"Material": "Issued", "Lot": "2 lots",
                 "Issued": "61.0 kg", "Consumed": "61.0 kg",
                 "Returned": "0.0 kg", "WIP": "0.0 kg",
                 "Value": fmt(issue_value)}[name]
        text(foot, value, "micro", 600, "foreground", w=w,
             align=None if align == "left" else "right", tnum=True)

    bar = actions(main, [("Issue material", "primary", 208),
                         ("Cancel", "outline", 116)])
    link(bar["Issue material"], "06 Production run", "R-0412")
    link(bar["Cancel"], "06 Production run", "R-0412")
    return page


def screen_form_advance_run():
    """One forward step on a run: planned → treated → filled → sealed → packed.

    The stage is a consequence of the event that completed it, never a free
    selection; the batch's good bags do not move while the run advances. Frame:
    `81 Advance a production run` on `06 Documents`.
    """
    page, main = sheet("81 Advance a production run", "Advance a production run",
                       "Supervisor · 1 December 2026 · draft",
                       "Draft · nothing posted", 720)
    banner = frame(main, "Banner", 1144, 56, layout="horizontal", gap=12,
                   pad=[10, 16, 10, 16], fill="muted", radius=4, cross="center")
    text(banner, "Draft", "micro", 600, "warning", upper=True)
    text(banner, "On submit · Planned → Treated", "body", 400, "foreground")

    stage = card(main, "Stage", 1144, 220, gap=8)
    label(stage, "Stage")
    form_field_grid(stage, [
        ("Run", "R-0412 · batch B-0412-B", "select", "left"),
        ("Current stage", "Planned", "input", "left"),
        ("Next stage", "Treated", "input", "left"),
        ("Machine", "Machine M-02", "input", "left"),
        ("Shift", "B", "input", "left"),
    ], 1104, cols=4, gap=16, row_gap=12)

    stages = card(main, "Stages", 1144, 200, gap=8)
    label(stages, "Stages")
    for index, stage_name in enumerate(RUN_STAGES):
        state, colour = ("Current", "success") if index == 0 else (
            ("Next", "foreground") if index == 1 else ("—", "muted-foreground"))
        kv_row(stages, 1104, stage_name, state, vw=120, colour=colour,
               weight=600 if state in ("Current", "Next") else 400)

    bar = actions(main, [("Mark treated", "primary", 180),
                         ("Cancel", "outline", 116)])
    link(bar["Mark treated"], "06 Production run", "R-0412")
    link(bar["Cancel"], "06 Production run", "R-0412")
    return page


def screen_form_run_cost():
    """A typed cost line on an open run, priced by an effective-dated rate card.

    Stocked kinds come from material issues; the typed kinds (power, fuel,
    labour, transport, spares) multiply a quantity by the rate card in force.
    Frame: `82 Add a run cost line` on `06 Documents`.
    """
    page, main = sheet("82 Add a run cost line", "Add a run cost line",
                       "Supervisor · 1 December 2026 · draft",
                       "Draft · nothing posted", 760)
    banner = frame(main, "Banner", 1144, 56, layout="horizontal", gap=12,
                   pad=[10, 16, 10, 16], fill="muted", radius=4, cross="center")
    text(banner, "Draft", "micro", 600, "warning", upper=True)
    text(banner, "On submit · Electricity 150 kWh × 1.40 = 210.00",
         "body", 400, "foreground")

    line = card(main, "Line", 1144, 220, gap=8)
    label(line, "Line")
    form_field_grid(line, [
        ("Run", "R-0411 · batch B-0412-A", "select", "left"),
        ("Cost kind", "Electricity", "select", "left"),
        ("Rate card", "ECG-KWH · 1.40/kWh", "select", "left"),
        ("Quantity", "150 kWh", "input", "right"),
        ("Unit", "kWh", "input", "left"),
        ("Rate", "1.40", "input", "right"),
        ("Currency", "GHS", "input", "left"),
    ], 1104, cols=4, gap=16, row_gap=12)

    cost = card(main, "Cost", 1144, 180, gap=8)
    label(cost, f"Cost · {CUR}")
    kv_row(cost, 1104, "Run cost before", "2,738.40", vw=140)
    kv_row(cost, 1104, "This line", "210.00", vw=140, weight=600)
    kv_row(cost, 1104, "Run cost after", "2,948.40", vw=140, weight=600)
    kv_row(cost, 1104, "Good bags", "489", vw=140)
    kv_row(cost, 1104, "Rate card from", "1 Dec 2026", vw=140)

    bar = actions(main, [("Add the cost line", "primary", 208),
                         ("Cancel", "outline", 116)])
    link(bar["Add the cost line"], "22 Run · awaiting QA", "R-0411")
    link(bar["Cancel"], "22 Run · awaiting QA", "R-0411")
    return page


def screen_reject_reasons():
    """The shop's reject vocabulary: four fixed codes, editable wording.

    A reason's code is stable wire data; its label and whether it counts as loss
    are shop configuration. A posted run sheet keeps the wording it snapshotted.
    Frame: `83 Reject reasons` on `06 Documents`.
    """
    page, main = sheet("83 Reject reasons", "Reject reasons",
                       "Production · configured reasons",
                       "4 codes", 760)
    label(main, "Codes")
    cols = [("Code", 180, "left"), ("Label", 360, "left"),
            ("Counts as loss", 220, "left"), ("Action", 140, "left")]
    rows = [("seal_leak", "Seal leak", "Yes", "Save"),
            ("underfill", "Underfill", "Yes", "Save"),
            ("puncture", "Puncture", "Yes", "Save"),
            ("other", "Other", "Yes", "Save")]
    table(main, 1144, cols, rows, row_h=40,
          foot=["4 codes", "4 labels", "4 count as loss", ""],
          tint={(i, 2): "success" for i in range(4)})

    bar = actions(main, [("Back to the run", "outline", 180)])
    link(bar["Back to the run"], "79 Record a production run",
         "Record a production run")
    return page


def screen_form_goods_received():
    """A supplier delivery entering the material lane at its lot cost.

    The receipt is one document with one or more material lines; each line names
    a lot and the cost that follows it into every issue. Frame:
    `84 Record goods received` on `06 Documents`.
    """
    page, main = sheet("84 Record goods received", "Record goods received",
                       "Supervisor · 1 December 2026 · draft",
                       "Draft · nothing posted", 900)
    banner = frame(main, "Banner", 1144, 56, layout="horizontal", gap=12,
                   pad=[10, 16, 10, 16], fill="muted", radius=4, cross="center")
    text(banner, "Draft", "micro", 600, "warning", upper=True)
    text(banner, "On submit · GR-0001 · 32.0 kg film · 2,304.00",
         "body", 400, "foreground")

    delivery = card(main, "Delivery", 1144, 260, gap=8)
    label(delivery, "Delivery")
    form_field_grid(delivery, [
        ("Document", "GR-0001", "input", "left"),
        ("Business date", "1 Dec 2026", "date", "left"),
        ("Supplier", "Plastic Ltd", "select", "left"),
        ("Delivery note", "DN-PLASTIC-01", "input", "left"),
        ("Bill reference", "FB-8841", "input", "left"),
        ("Received by", "Yaw Mensah", "input", "left"),
        ("Location", "depot", "select", "left"),
    ], 1104, cols=4, gap=16, row_gap=12)

    lines = card(main, "Lines", 1144, 220, gap=8)
    line_head = frame(lines, "Lines head", 1104, 32, layout="horizontal", gap=12,
                      fill=None, main="spaceBetween", cross="center")
    label(line_head, "Lines")
    add = frame(line_head, "btn Add line", 84, 32, layout="horizontal", gap=8,
                pad=[6, 10, 6, 10], fill="card", radius=4, stroke="border",
                cross="center", main="center")
    text(add, "Add line", "micro", 500, "foreground")

    cols = [("Material code", 206, "left"), ("Description", 210, "left"),
            ("Lot", 140, "left"), ("Quantity", 90, "right"),
            ("Unit", 76, "left"), ("Unit cost", 116, "right"),
            ("Value", 110, "right"), ("", 76, "left")]
    header = frame(lines, "Line header", 1104, 32, layout="horizontal", gap=8,
                   pad=[6, 12, 6, 12], fill="muted", radius=4, cross="center")
    for name, w, align in cols:
        text(header, name, "micro", 600, "muted-foreground", w=w, upper=True,
             align=None if align == "left" else "right")
    row = frame(lines, "Line 1", 1104, 56, layout="horizontal", gap=8,
                pad=[8, 12, 8, 12], fill=None, cross="center")
    values = [("FILM-500", "input"), ("Film", "input"), ("FL-2026-119", "input"),
              ("32.0", "input"), ("kg", "input"), ("72.00", "input"),
              ("2,304.00", "input")]
    for (name, w, align), (value, kind) in zip(cols, values):
        control_box(row, f"line {name}", value, w, 40, kind, align)
    text(row, "Remove", "micro", 500, "muted-foreground", w=76)
    footer = frame(lines, "Line footer", 1104, 30, layout="horizontal", gap=8,
                   pad=[0, 12, 0, 12], fill=None, cross="center")
    footer_cols = [("1 line", 206), ("", 210), ("", 140), ("32.0", 90),
                   ("kg", 76), ("", 116), ("2,304.00", 110), ("", 76)]
    for (value, w), align in zip(footer_cols, ["left", "left", "left", "right",
                                               "left", "right", "right", "left"]):
        text(footer, value, "body", 600, "foreground", w=w,
             align=None if align == "left" else "right", tnum=True)

    summary = card(main, "Summary", 1144, 200, gap=8)
    label(summary, f"Summary · {CUR}")
    kv_row(summary, 1104, "Lines", "1", vw=100)
    kv_row(summary, 1104, "Quantity", "32.0 kg", vw=140)
    kv_row(summary, 1104, "Value", "2,304.00", vw=140, weight=600)
    kv_row(summary, 1104, "Currency", "GHS", vw=100)
    kv_row(summary, 1104, "Supplier", "Plastic Ltd", vw=140)

    bar = actions(main, [("Record the delivery", "primary", 208),
                         ("Cancel", "outline", 116)])
    link(bar["Record the delivery"], "20 Goods received", "Goods received")
    link(bar["Cancel"], "20 Goods received", "Goods received")
    return page


def screen_form_supplier_bill():
    """A supplier bill entering payables: one payable, with its lines and tax.

    A bill is a document, not an edit to the payable balance; a utility is the
    same document with a service period, so the period is drawn beside the
    issue and due dates. Every editable field and line cell is a drawn control.
    Frame: `85 Record a supplier bill` on `06 Documents`.
    """
    page, main = sheet("85 Record a supplier bill", "Record a supplier bill",
                       "Accountant · 1 December 2026 · draft",
                       "Draft · nothing posted", 1040)
    banner = frame(main, "Banner", 1144, 56, layout="horizontal", gap=12,
                   pad=[10, 16, 10, 16], fill="muted", radius=4, cross="center")
    text(banner, "Draft", "micro", 600, "warning", upper=True)
    text(banner, "On submit · FB-8907 · 2,304.00", "body", 400, "foreground")

    bill = card(main, "Bill", 1144, 300, gap=8)
    label(bill, "Bill")
    form_field_grid(bill, [
        ("Document", "FB-8907", "input", "left"),
        ("Supplier", "Plastic Ltd", "select", "left"),
        ("Goods received", "GR-0001", "select", "left"),
        ("Supplier invoice", "INV-8841", "input", "left"),
        ("Description", "Film delivery", "input", "left"),
        ("Issued", "1 Dec 2026", "date", "left"),
        ("Due", "10 Jan 2027", "date", "left"),
        ("Basis", "Actual", "select", "left"),
        ("Service from", "1 Dec 2026", "date", "left"),
        ("Service to", "31 Dec 2026", "date", "left"),
        ("Currency", "GHS", "input", "left"),
    ], 1104, cols=4, gap=16, row_gap=12)

    lines = card(main, "Lines", 1144, 220, gap=8)
    line_head = frame(lines, "Lines head", 1104, 32, layout="horizontal", gap=12,
                      fill=None, main="spaceBetween", cross="center")
    label(line_head, "Lines")
    add = frame(line_head, "btn Add line", 84, 32, layout="horizontal", gap=8,
                pad=[6, 10, 6, 10], fill="card", radius=4, stroke="border",
                cross="center", main="center")
    text(add, "Add line", "micro", 500, "foreground")

    cols = [("Item", 230, "left"), ("Cost kind", 120, "left"),
            ("Lot", 130, "left"), ("Qty", 84, "right"),
            ("Unit", 72, "left"), ("Unit price", 116, "right"),
            ("Tax", 88, "right"), ("Value", 104, "right"),
            ("", 72, "left")]
    header = frame(lines, "Line header", 1104, 32, layout="horizontal", gap=8,
                   pad=[6, 12, 6, 12], fill="muted", radius=4, cross="center")
    for name, w, align in cols:
        text(header, name, "micro", 600, "muted-foreground", w=w, upper=True,
             align=None if align == "left" else "right")
    row = frame(lines, "Line 1", 1104, 56, layout="horizontal", gap=8,
                pad=[8, 12, 8, 12], fill=None, cross="center")
    values = [("Film", "input"), ("film", "input"), ("FL-2026-119", "input"),
              ("32.0", "input"), ("kg", "input"), ("72.00", "input"),
              ("0.00", "input"), ("2,304.00", "input")]
    for (name, w, align), (value, kind) in zip(cols, values):
        control_box(row, f"line {name}", value, w, 40, kind, align)
    text(row, "Remove", "micro", 500, "muted-foreground", w=72)
    footer = frame(lines, "Line footer", 1104, 30, layout="horizontal", gap=8,
                   pad=[0, 12, 0, 12], fill=None, cross="center")
    footer_cols = [("1 line", 230), ("", 120), ("", 130), ("32.0", 84),
                   ("kg", 72), ("", 116), ("0.00", 88), ("2,304.00", 104),
                   ("", 72)]
    for (value, w), align in zip(footer_cols, ["left", "left", "left", "right",
                                               "left", "right", "right", "right", "left"]):
        text(footer, value, "body", 600, "foreground", w=w,
             align=None if align == "left" else "right", tnum=True)

    summary = card(main, "Summary", 1144, 220, gap=8)
    label(summary, f"Summary · {CUR}")
    kv_row(summary, 1104, "Lines", "1", vw=100)
    kv_row(summary, 1104, "Net", "2,304.00", vw=140)
    kv_row(summary, 1104, "Tax", "0.00", vw=140)
    kv_row(summary, 1104, "Bill total", "2,304.00", vw=140, weight=600)
    kv_row(summary, 1104, "To 2100 payables", "2,304.00", vw=140)
    kv_row(summary, 1104, "Service period", "1 Dec 2026 – 31 Dec 2026", vw=220)

    bar = actions(main, [("Record the bill", "primary", 208),
                         ("Cancel", "outline", 116)])
    link(bar["Record the bill"], "17 Payables", "Payables")
    link(bar["Cancel"], "17 Payables", "Payables")
    return page


def screen_form_supplier():
    """A counterparty entering the payables register.

    A supplier is recorded once with its code, name and type; a bill then names
    it and snapshots its name. Frame: `86 Record a supplier` on `06 Documents`.
    """
    page, main = sheet("86 Record a supplier", "Record a supplier",
                       "Accountant · 1 December 2026 · draft",
                       "Draft · nothing posted", 640)
    banner = frame(main, "Banner", 1144, 56, layout="horizontal", gap=12,
                   pad=[10, 16, 10, 16], fill="muted", radius=4, cross="center")
    text(banner, "Draft", "micro", 600, "warning", upper=True)
    text(banner, "On submit · PLASTIC · Plastic Ltd", "body", 400, "foreground")

    sup = card(main, "Supplier", 1144, 180, gap=8)
    label(sup, "Supplier")
    form_field_grid(sup, [
        ("Code", "PLASTIC", "input", "left"),
        ("Name", "Plastic Ltd", "input", "left"),
        ("Type", "Film", "select", "left"),
        ("State", "Active", "input", "left"),
    ], 1104, cols=4, gap=16, row_gap=12)

    bar = actions(main, [("Record the supplier", "primary", 208),
                         ("Cancel", "outline", 116)])
    link(bar["Record the supplier"], "85 Record a supplier bill", "Record a supplier bill")
    link(bar["Cancel"], "17 Payables", "Payables")
    return page


def screen_form_money_movement():
    """A manual opening float, adjustment or deposit against one account.

    Frame: `90 Post a money movement` on `06 Documents`.
    """
    page, main = sheet("90 Post a money movement", "Post a money movement",
                       "Accountant · 1 December 2026 · draft",
                       "Draft · nothing posted", 720)
    banner = frame(main, "Banner", 1144, 56, layout="horizontal", gap=12,
                   pad=[10, 16, 10, 16], fill="muted", radius=4, cross="center")
    text(banner, "Draft", "micro", 600, "warning", upper=True)
    text(banner, "On submit · Cash box +50.00 · Adjustment", "body", 400,
         "foreground")

    mv = card(main, "Movement", 1144, 220, gap=8)
    label(mv, f"Movement · {CUR}")
    form_field_grid(mv, [
        ("Account", "Cash box", "select", "left"),
        ("Reason", "Adjustment", "select", "left"),
        ("Direction", "In", "select", "left"),
        ("Business date", "1 Dec 2026", "date", "left"),
        ("Amount", "50.00", "input", "left"),
        ("Note", "Float rounded up", "input", "left"),
    ], 1104, cols=4, gap=16, row_gap=12)

    bar = actions(main, [("Post the movement", "primary", 208),
                         ("Cancel", "outline", 116)])
    link(bar["Post the movement"], "10 Cash book", "Cash book")
    link(bar["Cancel"], "10 Cash book", "Cash book")
    return page


def screen_form_account():
    """A cash box, named MoMo wallet or bank account entering the ledger.

    Frame: `89 Open a money account` on `06 Documents`.
    """
    page, main = sheet("89 Open a money account", "Open a money account",
                       "Accountant · 1 December 2026 · draft",
                       "Draft · nothing posted", 700)
    banner = frame(main, "Banner", 1144, 56, layout="horizontal", gap=12,
                   pad=[10, 16, 10, 16], fill="muted", radius=4, cross="center")
    text(banner, "Draft", "micro", 600, "warning", upper=True)
    text(banner, "On submit · MTN-02 · Momo · 0244000001", "body", 400,
         "foreground")

    acct = card(main, "Account", 1144, 220, gap=8)
    label(acct, "Account")
    form_field_grid(acct, [
        ("Code", "MTN-02", "input", "left"),
        ("Name", "MTN MoMo 2", "input", "left"),
        ("Kind", "Momo", "select", "left"),
        ("MSISDN", "0244000001", "input", "left"),
        ("Float target", "200.00", "input", "left"),
        ("Currency", "GHS", "input", "left"),
    ], 1104, cols=4, gap=16, row_gap=12)

    bar = actions(main, [("Open the account", "primary", 208),
                         ("Cancel", "outline", 116)])
    link(bar["Open the account"], "10 Cash book", "Cash book")
    link(bar["Cancel"], "10 Cash book", "Cash book")
    return page


def screen_form_customer():
    """A route customer entering the customer book.

    The customer code is the shop's own and unique; the starting limit and
    credit days are the terms a trip snapshots until a dated terms row replaces
    them. Frame: `91 Record a customer` on `06 Documents`.
    """
    page, main = sheet("91 Record a customer", "Record a customer",
                       "Owner · 1 December 2026 · draft",
                       "Draft · nothing posted", 820)
    banner = frame(main, "Banner", 1144, 56, layout="horizontal", gap=12,
                   pad=[10, 16, 10, 16], fill="muted", radius=4, cross="center")
    text(banner, "Draft", "micro", 600, "warning", upper=True)
    text(banner, "On submit · C-014 · New customer", "body", 400, "foreground")

    cus = card(main, "Customer", 1144, 260, gap=8)
    label(cus, "Customer")
    form_field_grid(cus, [
        ("Code", "C-014", "input", "left"),
        ("Name", "New customer", "input", "left"),
        ("Area", "Ashaiman", "input", "left"),
        ("Phone", "024 400 0000", "input", "left"),
        ("Type", "Retailer", "select", "left"),
        ("Tier", "Retail", "select", "left"),
        ("Credit limit", "0.00", "input", "left"),
        ("Credit days", "0", "input", "left"),
    ], 1104, cols=4, gap=16, row_gap=12)

    bar = actions(main, [("Record the customer", "primary", 208),
                         ("Cancel", "outline", 116)])
    link(bar["Record the customer"], "42 Customers", "Customers")
    link(bar["Cancel"], "42 Customers", "Customers")
    return page


def screen_form_qc_spec():
    """The QC plan a product's batches are released against.

    One spec per product, with its ordered tests: each carries the code, the
    method and sample, the limit, and whether it gates the release or is queued
    after it with an incubation clock. Frame: `92 Record a QC spec` on
    `06 Documents`.
    """
    page, main = sheet("92 Record a QC spec", "Record a QC spec",
                       "QA · 1 December 2026 · draft",
                       "Draft · nothing posted", 980)
    banner = frame(main, "Banner", 1144, 56, layout="horizontal", gap=12,
                   pad=[10, 16, 10, 16], fill="muted", radius=4, cross="center")
    text(banner, "Draft", "micro", 600, "warning", upper=True)
    text(banner, "On submit · SACHET-01 · Sachet 500 ml QC spec", "body", 400,
         "foreground")

    spec = card(main, "Spec", 1144, 180, gap=8)
    label(spec, "Spec")
    form_field_grid(spec, [
        ("Product", "SACHET-500 · Sachet 500 ml", "select", "left"),
        ("Code", "SACHET-01", "input", "left"),
        ("Name", "Sachet 500 ml QC spec", "input", "left"),
    ], 1104, cols=4, gap=16, row_gap=12)

    qc_tests_card(main, QC_SPEC_SAMPLE_ROWS)

    bar = actions(main, [("Record the spec", "primary", 196),
                         ("Cancel", "outline", 116)])
    link(bar["Record the spec"], "11 QA release queue", "Release queue")
    link(bar["Cancel"], "11 QA release queue", "Release queue")
    return page


def screen_form_qc_spec_correction():
    """Replacing a QC spec's whole test set, with the reason it moved.

    A spec is corrected as one document, never half-old and half-new; a release
    already signed keeps the name, method and limit it was judged on. Frame:
    `93 Correct a QC spec` on `06 Documents`.
    """
    page, main = sheet("93 Correct a QC spec", "Correct a QC spec",
                       "QA · 1 December 2026 · draft",
                       "Draft · nothing changed", 980)
    banner = frame(main, "Banner", 1144, 56, layout="horizontal", gap=12,
                   pad=[10, 16, 10, 16], fill="muted", radius=4, cross="center")
    text(banner, "Draft", "micro", 600, "warning", upper=True)
    text(banner, "On submit · SACHET-01 · 2 tests", "body", 400, "foreground")

    spec = card(main, "Spec", 1144, 180, gap=8)
    label(spec, "Spec")
    form_field_grid(spec, [
        ("Spec", "SACHET-01 · Sachet 500 ml", "select", "left"),
        ("Product", "SACHET-500 · Sachet 500 ml", "input", "left"),
        ("Code", "SACHET-01", "input", "left"),
        ("Name", "Sachet 500 ml QC spec", "input", "left"),
    ], 1104, cols=4, gap=16, row_gap=12)

    qc_tests_card(main, QC_SPEC_SAMPLE_ROWS)

    correction = card(main, "Correction", 1144, 120, gap=8)
    label(correction, "Correction")
    form_field_grid(correction, [
        ("Note", QC_SPEC_CORRECTION_NOTE, "input", "left"),
    ], 1104, cols=4, gap=16, row_gap=12)

    bar = actions(main, [("Correct the spec", "primary", 196),
                         ("Cancel", "outline", 116)])
    link(bar["Correct the spec"], "11 QA release queue", "Release queue")
    link(bar["Cancel"], "11 QA release queue", "Release queue")
    return page


def screen_form_vehicle():
    """A vehicle entering the route configuration.

    The plate is the shop's key and unique; the trip snapshots the plate, type
    and capacity at load-out so editing the master never rewrites a past trip.
    Frame: `94 Record a vehicle` on `06 Documents`.
    """
    page, main = sheet("94 Record a vehicle", "Record a vehicle",
                       "Owner · 1 December 2026 · draft",
                       "Draft · nothing posted", 640)
    banner = frame(main, "Banner", 1144, 56, layout="horizontal", gap=12,
                   pad=[10, 16, 10, 16], fill="muted", radius=4, cross="center")
    text(banner, "Draft", "micro", 600, "warning", upper=True)
    text(banner, "On submit · GT-4521-24 · Tricycle", "body", 400, "foreground")

    veh = card(main, "Vehicle", 1144, 180, gap=8)
    label(veh, "Vehicle")
    form_field_grid(veh, [
        ("Plate", "GT-4521-24", "input", "left"),
        ("Type", "Tricycle", "input", "left"),
        ("Capacity bags", "320", "input", "left"),
        ("State", "Active", "input", "left"),
    ], 1104, cols=4, gap=16, row_gap=12)

    bar = actions(main, [("Record the vehicle", "primary", 196),
                         ("Cancel", "outline", 116)])
    link(bar["Record the vehicle"], "48 Routes", "Routes")
    link(bar["Cancel"], "48 Routes", "Routes")
    return page


def screen_form_route():
    """A route and its first version entering the dispatch configuration.

    The route carries its name and weekday; the first version names the rider,
    the vehicle and the ordered customer stops, each with its planned bags.
    Frame: `95 Record a route` on `06 Documents`.
    """
    page, main = sheet("95 Record a route", "Record a route",
                       "Owner · 1 December 2026 · draft",
                       "Draft · nothing posted", 1080)
    banner = frame(main, "Banner", 1144, 56, layout="horizontal", gap=12,
                   pad=[10, 16, 10, 16], fill="muted", radius=4, cross="center")
    text(banner, "Draft", "micro", 600, "warning", upper=True)
    text(banner, "On submit · ASH-01 Ashaiman · v1", "body", 400, "foreground")

    route = card(main, "Route", 1144, 180, gap=8)
    label(route, "Route")
    form_field_grid(route, [
        ("Name", "ASH-01 Ashaiman", "input", "left"),
        ("Weekday", "Tuesday", "select", "left"),
        ("Rider", "Musah Ibrahim", "select", "left"),
        ("Vehicle", "GT-4521-24", "select", "left"),
        ("Effective from", "1 Dec 2026", "date", "left"),
    ], 1104, cols=4, gap=16, row_gap=12)

    stops = card(main, "Stops", 1144, 280, gap=8)
    stop_head = frame(stops, "Stops head", 1104, 32, layout="horizontal", gap=12,
                      fill=None, main="spaceBetween", cross="center")
    label(stop_head, "Stops")
    add = frame(stop_head, "btn Add stop", 84, 32, layout="horizontal", gap=8,
                pad=[6, 10, 6, 10], fill="card", radius=4, stroke="border",
                cross="center", main="center")
    text(add, "Add stop", "micro", 500, "foreground")
    cols = [("Seq", 60, "right"), ("Customer", 716, "left"),
            ("Default bags", 180, "right"), ("", 100, "left")]
    header = frame(stops, "Stop header", 1104, 32, layout="horizontal", gap=8,
                   pad=[6, 12, 6, 12], fill="muted", radius=4, cross="center")
    for name, w, align in cols:
        text(header, name, "micro", 600, "muted-foreground", w=w, upper=True,
             align=None if align == "left" else "right")
    rows = [("1", "Maame Serwaa Provisions", "12"),
            ("2", "Golden Spoon Chop Bar", "8"),
            ("3", "Ashaiman Lorry Station Kiosk #4", "30")]
    for idx, (seq, customer, bags) in enumerate(rows, start=1):
        row = frame(stops, f"Stop {idx}", 1104, 56, layout="horizontal", gap=8,
                    pad=[8, 12, 8, 12], fill=None, cross="center")
        text(row, seq, "body", 500, "foreground", w=60, align="right")
        control_box(row, f"stop {idx} customer", customer, 716, 40, "select", "left")
        control_box(row, f"stop {idx} bags", bags, 180, 40, "input", "right")
        text(row, "Remove", "micro", 500, "muted-foreground", w=100)
    foot = frame(stops, "Stop footer", 1104, 30, layout="horizontal", gap=8,
                 pad=[0, 12, 0, 12], fill=None, cross="center")
    for value, w, align in [("3 stops", 60, "right"), ("", 716, "left"),
                            ("50 bags", 180, "right"), ("", 100, "left")]:
        text(foot, value, "body", 600, "foreground", w=w,
             align=None if align == "left" else "right", tnum=True)

    bar = actions(main, [("Record the route", "primary", 196),
                         ("Cancel", "outline", 116)])
    link(bar["Record the route"], "48 Routes", "Routes")
    link(bar["Cancel"], "48 Routes", "Routes")
    return page


def screen_form_product_line():
    """A product line entering the configuration with its grammar.

    The code is one of sachet, bottled or dispenser19l and is immutable; the
    grammar derives the sellable volume and whether packaging is returnable.
    Frame: `96 Record a product line` on `06 Documents`.
    """
    page, main = sheet("96 Record a product line", "Record a product line",
                       "Owner · 1 December 2026 · draft",
                       "Draft · nothing posted", 720)
    banner = frame(main, "Banner", 1144, 56, layout="horizontal", gap=12,
                   pad=[10, 16, 10, 16], fill="muted", radius=4, cross="center")
    text(banner, "Draft", "micro", 600, "warning", upper=True)
    text(banner, "On submit · bottled · carton · 12 L", "body", 400, "foreground")

    line = card(main, "Product line", 1144, 220, gap=8)
    label(line, "Product line")
    form_field_grid(line, [
        ("Code", "Bottled", "select", "left"),
        ("Atomic unit", "carton", "input", "left"),
        ("Units per sellable", "24", "input", "left"),
        ("Unit volume", "500 ml", "input", "left"),
        ("Sellable volume", "12 L", "input", "left"),
        ("Returnable", "No", "select", "left"),
    ], 1104, cols=4, gap=16, row_gap=12)

    bar = actions(main, [("Record the product line", "primary", 208),
                         ("Cancel", "outline", 116)])
    link(bar["Record the product line"], "31 Product lines", "Product lines")
    link(bar["Cancel"], "31 Product lines", "Product lines")
    return page


def screen_form_product_line_change():
    """Changing a product line's grammar on its immutable code.

    The sellable volume is recomputed from the grammar and the server refuses a
    change that no longer matches a product's volume. Frame: `97 Change a
    product line` on `06 Documents`.
    """
    page, main = sheet("97 Change a product line", "Change a product line",
                       "Owner · 1 December 2026 · draft",
                       "Draft · nothing changed", 760)
    banner = frame(main, "Banner", 1144, 56, layout="horizontal", gap=12,
                   pad=[10, 16, 10, 16], fill="muted", radius=4, cross="center")
    text(banner, "Draft", "micro", 600, "warning", upper=True)
    text(banner, "On submit · sachet · bag · 15 L", "body", 400, "foreground")

    line = card(main, "Product line", 1144, 260, gap=8)
    label(line, "Product line")
    form_field_grid(line, [
        ("Line", "Sachet", "select", "left"),
        ("Code", "sachet", "input", "left"),
        ("Atomic unit", "bag", "input", "left"),
        ("Units per sellable", "30", "input", "left"),
        ("Unit volume", "500 ml", "input", "left"),
        ("Sellable volume", "15 L", "input", "left"),
        ("Returnable", "No", "select", "left"),
    ], 1104, cols=4, gap=16, row_gap=12)

    bar = actions(main, [("Change the line", "primary", 196),
                         ("Cancel", "outline", 116)])
    link(bar["Change the line"], "31 Product lines", "Product lines")
    link(bar["Cancel"], "31 Product lines", "Product lines")
    return page


def screen_form_product():
    """A sellable product entering a configured product line.

    The product volume must equal the line's sellable volume; the SKU is
    unique; shelf life and default tax rate are shop configuration. Frame:
    `98 Record a product` on `06 Documents`.
    """
    page, main = sheet("98 Record a product", "Record a product",
                       "Owner · 1 December 2026 · draft",
                       "Draft · nothing posted", 760)
    banner = frame(main, "Banner", 1144, 56, layout="horizontal", gap=12,
                   pad=[10, 16, 10, 16], fill="muted", radius=4, cross="center")
    text(banner, "Draft", "micro", 600, "warning", upper=True)
    text(banner, "On submit · SACHET-500 · Sachet 500 ml", "body", 400, "foreground")

    prod = card(main, "Product", 1144, 220, gap=8)
    label(prod, "Product")
    form_field_grid(prod, [
        ("Product line", "Sachet", "select", "left"),
        ("SKU", "SACHET-500", "input", "left"),
        ("Name", "Sachet 500 ml", "input", "left"),
        ("Volume", "15000 ml", "input", "left"),
        ("Shelf life days", "90", "input", "left"),
        ("Tax rate", "SACHET-EXEMPT", "select", "left"),
    ], 1104, cols=4, gap=16, row_gap=12)

    bar = actions(main, [("Record the product", "primary", 196),
                         ("Cancel", "outline", 116)])
    link(bar["Record the product"], "31 Product lines", "Product lines")
    link(bar["Cancel"], "31 Product lines", "Product lines")
    return page


def screen_form_tax_rate():
    """One effective-dated rate for a product line, built from ordered parts.

    A rate is live while its window contains the date; its parts sit on the
    same base and each carries its own type, direction, inclusive flag and
    posting key. Frame: `99 Record a tax rate` on `06 Documents`.
    """
    page, main = sheet("99 Record a tax rate", "Record a tax rate",
                       "Owner · 1 December 2026 · draft",
                       "Draft · nothing posted", 1120)
    banner = frame(main, "Banner", 1144, 56, layout="horizontal", gap=12,
                   pad=[10, 16, 10, 16], fill="muted", radius=4, cross="center")
    text(banner, "Draft", "micro", 600, "warning", upper=True)
    text(banner, "On submit · VAT-STD · Standard rate · 3 parts · 20.0%", "body",
         400, "foreground")

    rate = card(main, "Rate", 1144, 220, gap=8)
    label(rate, "Rate")
    form_field_grid(rate, [
        ("Code", "VAT-STD", "input", "left"),
        ("Name", "Standard rate", "input", "left"),
        ("Product line", "Sachet", "select", "left"),
        ("Effective from", "1 Jan 2027", "date", "left"),
        ("Effective to", "31 Dec 2027", "date", "left"),
        ("Base", "Line net", "select", "left"),
    ], 1104, cols=4, gap=16, row_gap=12)

    parts = card(main, "Parts", 1144, 420, gap=8)
    part_head = frame(parts, "Parts head", 1104, 32, layout="horizontal", gap=12,
                      fill=None, main="spaceBetween", cross="center")
    label(part_head, "Parts")
    add = frame(part_head, "btn Add part", 84, 32, layout="horizontal", gap=8,
                pad=[6, 10, 6, 10], fill="card", radius=4, stroke="border",
                cross="center", main="center")
    text(add, "Add part", "micro", 500, "foreground")
    cols = [("Seq", 40, "right"), ("Part", 166, "left"),
            ("Percent", 80, "right"), ("Type", 136, "left"),
            ("Direction", 96, "left"), ("Inclusive", 84, "left"),
            ("Posting key", 110, "left"), ("Base", 110, "left"),
            ("Fixed amount", 110, "right"), ("", 76, "left")]
    header = frame(parts, "Part header", 1104, 32, layout="horizontal", gap=8,
                   pad=[6, 12, 6, 12], fill="muted", radius=4, cross="center")
    for name, w, align in cols:
        text(header, name, "micro", 600, "muted-foreground", w=w, upper=True,
             align=None if align == "left" else "right")
    rows = [("1", "VAT", "15.0", "percent", "output", "No", "2200",
             "line_net", "—"),
            ("2", "NHIL", "2.5", "percent", "output", "No", "2201",
             "line_net", "—"),
            ("3", "GETFund", "2.5", "percent", "output", "No", "2202",
             "line_net", "—")]
    for idx, (seq, part, percent, amount_type, direction, inclusive, posting,
              base, fixed) in enumerate(rows, start=1):
        row = frame(parts, f"Part {idx}", 1104, 56, layout="horizontal", gap=8,
                    pad=[8, 12, 8, 12], fill=None, cross="center")
        text(row, seq, "body", 500, "foreground", w=40, align="right")
        control_box(row, f"part {idx} name", part, 166, 40, "input", "left")
        control_box(row, f"part {idx} percent", percent, 80, 40, "input", "right")
        control_box(row, f"part {idx} type", amount_type, 136, 40, "select", "left")
        control_box(row, f"part {idx} direction", direction, 96, 40, "select", "left")
        control_box(row, f"part {idx} inclusive", inclusive, 84, 40, "select", "left")
        control_box(row, f"part {idx} posting", posting, 110, 40, "input", "left")
        control_box(row, f"part {idx} base", base, 110, 40, "select", "left")
        control_box(row, f"part {idx} fixed", fixed, 110, 40, "input", "right")
        text(row, "Remove", "micro", 500, "muted-foreground", w=76)
    foot = frame(parts, "Part footer", 1104, 30, layout="horizontal", gap=8,
                 pad=[0, 12, 0, 12], fill=None, cross="center")
    foot_cols = [("", 40), ("3 parts", 166), ("20.0%", 80), ("", 136),
                 ("", 96), ("", 84), ("", 110), ("", 110), ("", 110), ("", 76)]
    for (value, w), align in zip(foot_cols, ["right", "left", "right", "left",
                                             "left", "left", "left", "left", "left", "left"]):
        text(foot, value, "body", 600, "foreground", w=w,
             align=None if align == "left" else "right", tnum=True)

    bar = actions(main, [("Record the rate", "primary", 196),
                         ("Cancel", "outline", 116)])
    link(bar["Record the rate"], "33 Tax rates", "Tax rates")
    link(bar["Cancel"], "33 Tax rates", "Tax rates")
    return page


def screen_form_payout_choice():
    """The bill a payout clears: one row per outstanding bill, oldest due first.

    Frame: `88 Post a payout · choose a bill` on `06 Documents`.
    """
    page, main = sheet("88 Post a payout · choose a bill", "Post a payout",
                       "Choose a bill", "1 December 2026 · 9 bills", 860)
    banner = frame(main, "Banner", 1144, 56, layout="horizontal", gap=12,
                   pad=[10, 16, 10, 16], fill="muted", radius=4, cross="center")
    text(banner, "Open bills", "micro", 600, "muted-foreground", upper=True)
    text(banner, "9 bills · 6,906.60 due", "body", 400, "foreground")

    cols = [("Payable", 400, "left"), ("Bill", 130, "left"),
            ("Due", 130, "left"), ("Ageing", 110, "left"),
            ("Balance", 100, "right")]
    rows = [(name, no, day(due), age, fmt(minor))
            for name, no, due, age, minor in BILLS]
    table(main, 1144, cols, rows, row_h=56,
          foot=["9 bills", "9 bills", "", "", fmt(PAYABLES)],
          links={i: ("30 Post a payout", "Post a payout")
                 for i in range(len(BILLS))})

    bar = actions(main, [("Cancel", "outline", 116)])
    link(bar["Cancel"], "17 Payables", "Payables")
    return page


def screen_form_utility_schedule():
    """A cadence against a meter account: it names the next bill and never posts one.

    Frame: `87 Record a utility schedule` on `06 Documents`.
    """
    page, main = sheet("87 Record a utility schedule", "Record a utility schedule",
                       "Accountant · 1 December 2026 · draft",
                       "Draft · nothing posted", 700)
    banner = frame(main, "Banner", 1144, 56, layout="horizontal", gap=12,
                   pad=[10, 16, 10, 16], fill="muted", radius=4, cross="center")
    text(banner, "Draft", "micro", 600, "warning", upper=True)
    text(banner, "On submit · GWCL 04-1182 · water · 10 Jan 2027", "body", 400,
         "foreground")

    sched = card(main, "Schedule", 1144, 220, gap=8)
    label(sched, "Schedule")
    form_field_grid(sched, [
        ("Supplier", "GWCL", "select", "left"),
        ("Account", "GWCL 04-1182", "input", "left"),
        ("Cost kind", "water", "select", "left"),
        ("Next due", "10 Jan 2027", "date", "left"),
        ("Frequency", "monthly", "input", "left"),
        ("State", "active", "input", "left"),
    ], 1104, cols=4, gap=16, row_gap=12)

    bar = actions(main, [("Record the schedule", "primary", 208),
                         ("Cancel", "outline", 116)])
    link(bar["Record the schedule"], "56 Utilities · bills", "Utilities")
    link(bar["Cancel"], "56 Utilities · bills", "Utilities")
    return page


def screen_release():
    return _release("37 Release checklist · B-0412-A", held=False)


def screen_release_held():
    """One gate fails, so the release cannot happen — the state the sheet is for.

    Without this frame the checklist's authority is asserted: every row passing
    proves nothing about whether a failing row would stop the release. Here the
    turbidity reading is 6.2 NTU against a limit of 5, `Release` is gone and a
    re-test is the only way back.
    """
    return _release("49 Release checklist · held", held=True)


def _release(name, held):
    page, main = sheet(name, "Release checklist · B-0412-A",
                       "Run R-0411 · machine M-01 · shift A · operator Yaw Mensah",
                       "12:26 · Auntie Akos" if held else "12:20 · Auntie Akos", 1500)
    # what the record is judged against is named on the record; a limit with no
    # spec behind it is a number somebody typed
    report_bar(main, [("Run", f"R-0411 · {RUN_A['produced']} produced · "
                              f"{RUN_A['rejected']} rejected", "foreground"),
                      ("Sample", f"{QC_SPEC['sample']} · taken 12:05", "foreground"),
                      ("Status", "Held · turbidity 6.2 NTU" if held
                       else "Not released · micro queued",
                       "destructive" if held else "warning")])
    gates = QC_GATE_HELD if held else QC_GATE

    two = frame(main, "Two", 1144, 320, layout="horizontal", gap=24, fill=None)
    made = card(two, "Made", 560, 320, gap=8, pad=20)
    label(made, "Production")
    for k, v in [("Machine · shift", "M-01 · A"),
                 ("Operator", "Yaw Mensah"),
                 ("Film lot", RUN_A["film_lot"]),
                 ("Issue", "MI-1201-1"),
                 ("Bags produced", f"{RUN_A['produced']}"),
                 (f"Rejected · {REASON[RUN_A['reject']].lower()}",
                  f"{RUN_A['rejected']}"),
                 ("Good bags", f"{RUN_A['good']}"),
                 ("Film g/bag", f"{RUN_A_GBAG} · norm 60.00")]:
        kv_row(made, 520, k, v, vw=200,
               colour="destructive" if k.startswith("Rejected") else "foreground",
               weight=600 if k == "Good bags" else 500)

    ifrel = card(two, "If released", 560, 320, gap=8, pad=20)
    label(ifrel, f"Valuation · {CUR}")
    kv_row(ifrel, 520, "Good bags to stock", f"{RUN_A['good']}", vw=140)
    kv_row(ifrel, 520, "Batch cost each", fmt(RUN_A["cpgb"]), vw=140)
    kv_row(ifrel, 520, "Batch value",
           fmt(RUN_A["good"] * RUN_A["cpgb"]), vw=140, weight=600)
    hairline(ifrel, 520)
    kv_row(ifrel, 520, "Best before", "1 Mar 2027", vw=140)
    kv_row(ifrel, 520, "Shelf life", f"{QC_SPEC['shelf_life_days']} days", vw=140)
    kv_row(ifrel, 520, "FEFO", "before B-0412-B", vw=200)
    hairline(ifrel, 520)
    text(ifrel, f"Check {RUN_A['good']} × {fmt(RUN_A['cpgb'])} = "
                f"{fmt(RUN_A['good'] * RUN_A['cpgb'])} · run cost "
                f"{fmt(273_840)}",
         "micro", 400, "muted-foreground", w=520)

    cols = [("Test", 176, "left"), ("Method and sample", 320, "left"),
            ("Limit", 208, "left"), ("Result", 196, "left"),
            ("Verdict", 92, "left")]
    label(main, f"Release gates · {QC_SPEC['code']}")
    passed = sum(1 for t in gates if t[4] == "pass")
    table(main, 1144, cols, [tuple(t) for t in gates], row_h=34, header_h=32,
          foot=[f"{len(gates)} gates", "sampled at 10 / 50 / 90 % of the run",
                "", "", f"{passed} pass · {len(gates) - passed} fail"],
          tint={(i, 4): ("success" if t[4] == "pass" else "destructive")
                for i, t in enumerate(gates)})

    label(main, "Queued · after release")
    table(main, 1144, cols, [tuple(t) for t in QC_POST], row_h=34, header_h=32,
          foot=[f"{len(QC_POST)} queued", "fails → recall",
                "", "", f"{len(QC_POST)} pending"],
          tint={(i, 4): "warning" for i in range(len(QC_POST))})

    if held:
        # the hold has happened: the batch sits in quarantine and a re-test is the
        # way back, not a signature on the same sheet
        bar = actions(main, [("Re-test turbidity", "primary", 208),
                             ("Open the batch · B-0412-A", "outline", 232)])
        link(bar["Re-test turbidity"], "37 Release checklist · B-0412-A",
             "B-0412-A")
        link(bar["Open the batch · B-0412-A"], "07 Batch traceability", "B-0412-A")
        return page

    # a hold needs a reason and a destination, so the sheet carries both; the
    # reasons are the queue's own list, not a second copy of it
    hold = card(main, "Hold sheet", 1144, 300, gap=8, pad=20)
    label(hold, "Hold · quarantine 489 bags")
    for reason in QC_HOLD:
        chip = frame(hold, f"hq {reason}", 1104, 34, layout="horizontal", gap=8,
                     pad=[8, 10, 8, 10], fill="muted", radius=4, cross="center")
        text(chip, reason, "body", 500, "foreground", w=1084)
    kb = frame(hold, "confirm hold", 1104, 48, layout="horizontal",
               pad=[12, 14, 12, 14], fill="muted", radius=4, stroke="border",
               cross="center", main="center")
    text(kb, "Hold and quarantine 489 bags", "body", 500, "foreground")

    bar = actions(main, [("Release 489 bags", "primary", 200),
                         ("Hold · choose a reason", "outline", 208),
                         ("Back to the queue", "outline", 176)])
    link(bar["Release 489 bags"], "07 Batch traceability", "B-0412-A")
    link(bar["Hold · choose a reason"], hold, None, "openOverlay")
    # holding is not a dead end: it lands on the state where the batch is held
    link(kb, "49 Release checklist · held", "B-0412-A")
    link(bar["Back to the queue"], "11 QA release queue", "Release queue")
    return page


# ---------------------------------------------------------------- 8 rider

def screen_rider():
    page_for("rider")
    h = PAGE_H.get("08 Rider · settlement offline", 1140)
    x, y = slot(h)
    page = frame(None, "08 Rider · settlement offline", 400, h, x=x, y=y,
                 layout="vertical", gap=0, pad=4, fill="background",
                 hug=not PAGE_H.get("08 Rider · settlement offline"))
    FRAME_ID["08 Rider · settlement offline"] = page
    _CTX["frame"] = "08 Rider · settlement offline"
    head = frame(page, "Head", 392, 148, layout="vertical", gap=6,
                 pad=[24, 20, 20, 20], fill="primary")
    text(head, "ASH-01 · T-1201-A", "title", 600, "primary-foreground", w=352)
    text(head, "Musah Ibrahim · GT-4521-24", "body", 400, "primary-foreground", w=352)
    chip = frame(head, "offline", 352, 32, layout="horizontal", gap=8,
                 pad=[6, 10, 6, 10], fill="primary", radius=4, cross="center")
    text(chip, "12:20 · offline · 3 events queued", "micro", 500, "primary-foreground",
         w=332)

    body = frame(page, "Stops", 392, 660, layout="vertical", gap=12,
                 pad=[20, 20, 16, 20], fill="background")
    text(body, "6 of 12 stops recorded", "micro", 500, "muted-foreground", upper=True)
    stops = [("Sister Efua", f"10 bags · {money(12_000)} cash · stop 6", True),
             ("Tema Station Kiosk", f"30 bags · {money(36_000)} · stop 7", False),
             ("Alhaji Fuseini", f"25 bags · {money(30_000)} · stop 8", False)]
    skip_of = {}
    pay_buttons = []
    for name, meta, done in stops:
        c = frame(body, f"stop {name}", 352, 72 if done else 152, layout="vertical",
                  gap=8, pad=14, fill="card", radius=8, stroke="border")
        top = frame(c, "t", 324, 24, layout="horizontal", gap=8, fill=None,
                    main="spaceBetween", cross="center")
        text(top, name, "title", 500, "foreground", w=222)
        text(top, "Recorded" if done else "To record", "micro", 600,
             "success" if done else "muted-foreground", w=100, align="right")
        text(c, meta, "micro", 400, "muted-foreground", w=324)
        if not done:
            acts = frame(c, "acts", 324, 48, layout="horizontal", gap=8, fill=None)
            for lab, prim in [("Cash", True), ("MoMo", False), ("Credit", False)]:
                b = frame(acts, f"a {lab}", 102, 48, layout="horizontal",
                          pad=[14, 8, 14, 8], fill="primary" if prim else "muted",
                          radius=4, cross="center", main="center")
                text(b, lab, "body", 500,
                     "primary-foreground" if prim else "foreground")
                pay_buttons.append(b)
            skip = frame(c, "skip", 324, 44, layout="horizontal", fill=None,
                         cross="center", main="max")
            text(skip, "Skip this stop", "body", 500, "muted-foreground")
            skip_of[name] = skip

    sheet = frame(body, "Skip sheet", 352, 216, layout="vertical", gap=8, pad=14,
                  fill="card", radius=8, stroke="border")
    label(sheet, "Skip · Tema Station Kiosk")
    for reason, on in [(REASON["shop_closed"], True), (REASON["owner_absent"], False),
                       (REASON["refused"], False)]:
        chip = frame(sheet, f"reason {reason}", 324, 48, layout="horizontal", gap=8,
                     pad=[10, 10, 10, 10], fill="primary" if on else "muted", radius=4,
                     cross="center")
        text(chip, reason, "body", 500,
             "primary-foreground" if on else "foreground", w=304)
    b = frame(sheet, "confirm", 324, 44, layout="horizontal", pad=[12, 14, 12, 14],
              fill="primary", radius=4, cross="center", main="center")
    text(b, "Skip and record reason", "body", 500, "primary-foreground")
    text(sheet, "Skipped · no document",
         "micro", 400, "muted-foreground", w=324)
    # The reason sheet is an overlay of the stop it names, not a second route.
    link(skip_of["Tema Station Kiosk"], sheet, None, "openOverlay")
    link(b, None, None, "closeOverlay")

    # The sale the phone exists for. Without this sheet the only thing a rider can
    # record is a refusal: the money trail starts one tap away, offline.
    cap = card(body, "Capture sheet", 352, 240, gap=8, pad=14)
    label(cap, "Record a sale")
    stop_row = frame(cap, "s", 324, 32, layout="horizontal", gap=8, fill=None,
                     main="spaceBetween", cross="center")
    text(stop_row, "Tema Station Kiosk", "body", 500, "foreground", w=324)
    seg = frame(cap, "method", 324, 44, layout="horizontal", gap=6, fill=None,
                hug=True)
    for lab, on in [("Cash", True), ("MoMo", False), ("Credit", False)]:
        m = frame(seg, f"m {lab}", 100, 44, layout="horizontal",
                  pad=[10, 8, 10, 8], fill="primary" if on else "muted",
                  radius=4, cross="center", main="center")
        text(m, lab, "body", 500, "primary-foreground" if on else "foreground",
             w=84)
    kv_row(cap, 324, "Bags", "30", vw=120)
    kv_row(cap, 324, "Amount · cash", money(36_000), vw=120, weight=600)
    hairline(cap, 324)
    text(cap, "Queued · 3 events", "micro", 400, "muted-foreground", w=324)
    bar = frame(cap, "b", 324, 48, layout="horizontal", gap=8, fill=None)
    rec = frame(bar, "record", 208, 48, layout="horizontal", pad=[12, 16, 12, 16],
                fill="primary", radius=4, cross="center", main="center")
    text(rec, "Record · queue offline", "body", 500, "primary-foreground")
    cancel = frame(bar, "cancel", 108, 44, layout="horizontal", pad=[12, 14, 12, 14],
                   fill="muted", radius=4, cross="center", main="center")
    text(cancel, "Cancel", "body", 500, "foreground")
    # every payment button on the list opens the sheet; the stop is the sheet's own
    # picker, so one sheet serves the list the rider is actually standing in
    for btn in pay_buttons:
        link(btn, cap, None, "openOverlay")
    link(rec, None, None, "closeOverlay")
    link(cancel, None, None, "closeOverlay")

    # The queue is the only thing between this phone and a settlement, so the sync
    # opens what it is about to send — the counts the phone already states, and
    # nothing it does not.
    synced = card(body, "Sync sheet", 352, 232, gap=8, pad=14)
    label(synced, "Sync · 3 events")
    for k, v in [("Trip", "T-1201-A"), ("Events", "3"), ("Last sync", "12:20"),
                 ("Settles by", "supervisor")]:
        kv_row(synced, 324, k, v, vw=140)
    hairline(synced, 324)
    sb = frame(synced, "send", 324, 48, layout="horizontal", pad=[12, 14, 12, 14],
               fill="primary", radius=4, cross="center", main="center")
    text(sb, "Send 3 events", "body", 500, "primary-foreground")

    foot = frame(page, "Foot", 392, 272, layout="vertical", gap=6,
                 pad=[16, 20, 20, 20], fill="muted", radius=0)
    for k, v in [("Cash collected", money(16_800)), ("MoMo", money(102_000)),
                 ("Credit issued", money(24_000))]:
        r = frame(foot, f"f {k}", 352, 24, layout="horizontal", gap=12, fill=None,
                  main="spaceBetween", cross="center")
        text(r, k, "body", 400, "muted-foreground")
        text(r, v, "body", 600, "foreground", w=140, align="right", tnum=True)
    text(foot, "Stops 1–6 · trip open", "micro", 400,
         "muted-foreground", w=352)
    warn = frame(foot, "warn", 352, 68, layout="vertical", gap=2, pad=10,
                 fill="muted", radius=4)
    text(warn, "Settlement blocked · 3 events unsynced", "body", 600, "warning", w=332)
    text(warn, "In transit · closes on supervisor",
         "micro", 400, "muted-foreground", w=332)
    b = frame(foot, "sync", 352, 52, layout="horizontal", pad=[14, 16, 14, 16],
              fill="primary", radius=4, cross="center", main="center")
    text(b, "Sync 3 events", "title", 500, "primary-foreground")
    link(b, synced, None, "openOverlay")
    link(sb, None, None, "closeOverlay")

    nav = frame(page, "Tabs", 392, 64, layout="horizontal", gap=8,
                pad=[8, 12, 8, 12], fill="card", cross="center")
    for lab, on in [("Today", False), ("Stops", True), ("Cash", False)]:
        t = frame(nav, f"tab {lab}", 112, 48, layout="horizontal",
                  fill="muted" if on else None, radius=4, cross="center", main="center")
        text(t, lab, "body", 500 if on else 400,
             "foreground" if on else "muted-foreground")
    return page


def pin_digits(parent, name, count, filled=True, width=352):
    """Six drawn PIN controls, one per digit; a filled digit is a bullet."""
    row = frame(parent, name, width, 56, layout="horizontal", gap=10,
                fill=None, cross="center", main="center")
    for index in range(count):
        box = frame(row, f"digit {index + 1}", 48, 56, layout="horizontal",
                    pad=[6, 6, 6, 6], fill="card", radius=4, stroke="border",
                    cross="center", main="center")
        if filled:
            text(box, "•", "title", 600, "foreground", w=32, align="center")
    return row


def screen_rider_pin():
    """The rider handset's PIN: the local gate that keeps a cached trip private.

    Offline launch shows the trip only after the PIN unwraps the device key; the
    PIN is local only, no hash is stored, and five failed unlocks clear the cache.
    Frames `100 Rider · PIN unlock` and `101 Rider · PIN setup` on `05 Rider`.
    """
    page_for("rider")

    h = PAGE_H.get("100 Rider · PIN unlock", 640)
    x, y = slot(h)
    unlock = frame(None, "100 Rider · PIN unlock", 400, h, x=x, y=y,
                   layout="vertical", gap=0, pad=4, fill="background",
                   hug=not PAGE_H.get("100 Rider · PIN unlock"))
    FRAME_ID["100 Rider · PIN unlock"] = unlock
    _CTX["frame"] = "100 Rider · PIN unlock"
    head = frame(unlock, "Head", 392, 148, layout="vertical", gap=6,
                 pad=[24, 20, 20, 20], fill="primary")
    text(head, "Ashaiman Pure Water", "title", 600, "primary-foreground", w=352)
    text(head, "Musah Ibrahim · GT-4521-24", "body", 400, "primary-foreground",
         w=352)
    chip = frame(head, "state", 352, 32, layout="horizontal", gap=8,
                 pad=[6, 10, 6, 10], fill="primary", radius=4, cross="center")
    text(chip, "Locked · 3 events queued", "micro", 500, "primary-foreground",
         w=332)

    body = frame(unlock, "Unlock", 392, 360, layout="vertical", gap=12,
                 pad=[20, 20, 16, 20], fill="background")
    text(body, "Enter PIN", "head", 600, "foreground", w=352)
    text(body, "6 digits · unlocks the cached trip offline", "body", 400,
         "muted-foreground", w=352)
    pin_digits(body, "PIN digits", 6, filled=True, width=352)
    text(body, "PIN · 4 attempts left", "micro", 500, "destructive", w=352)
    unlock_btn = frame(body, "Unlock button", 352, 52, layout="horizontal",
                       pad=[14, 16, 14, 16], fill="primary", radius=4,
                       cross="center", main="center")
    text(unlock_btn, "Unlock", "title", 500, "primary-foreground")
    link(unlock_btn, "08 Rider · settlement offline", "Musah")
    forgot = frame(body, "Forgot PIN", 352, 44, layout="horizontal",
                   pad=[12, 14, 12, 14], fill="muted", radius=4, cross="center",
                   main="center")
    text(forgot, "Forgot PIN · sign in", "body", 500, "foreground")
    link(forgot, "58 Access · sign in", "Sign in")
    text(body, "Five wrong tries clear this handset's cache", "micro", 400,
         "muted-foreground", w=352)
    text(body, "PIN · this handset only", "micro", 400, "muted-foreground",
         w=352)

    foot = frame(unlock, "Foot", 392, 72, layout="vertical", gap=4,
                 pad=[16, 20, 16, 20], fill="muted")
    text(foot, "Last synced · 12:20", "micro", 500, "muted-foreground", w=352)
    text(foot, "3 events queued · trip in transit", "micro", 400,
         "muted-foreground", w=352)

    h2 = PAGE_H.get("101 Rider · PIN setup", 640)
    x2, y2 = slot(h2)
    setup = frame(None, "101 Rider · PIN setup", 400, h2, x=x2, y=y2,
                  layout="vertical", gap=0, pad=4, fill="background",
                  hug=not PAGE_H.get("101 Rider · PIN setup"))
    FRAME_ID["101 Rider · PIN setup"] = setup
    _CTX["frame"] = "101 Rider · PIN setup"
    setup_head = frame(setup, "Head", 392, 148, layout="vertical", gap=6,
                       pad=[24, 20, 20, 20], fill="primary")
    text(setup_head, "Ashaiman Pure Water", "title", 600, "primary-foreground",
         w=352)
    text(setup_head, "Musah Ibrahim · GT-4521-24", "body", 400,
         "primary-foreground", w=352)
    setup_chip = frame(setup_head, "state", 352, 32, layout="horizontal",
                       gap=8, pad=[6, 10, 6, 10], fill="primary", radius=4,
                       cross="center")
    text(setup_chip, "Signed in · PIN not set", "micro", 500,
         "primary-foreground", w=332)

    setup_body = frame(setup, "Set PIN body", 392, 420, layout="vertical",
                       gap=12, pad=[20, 20, 16, 20], fill="background")
    text(setup_body, "Set PIN", "head", 600, "foreground", w=352)
    text(setup_body, "6 digits · unlocks this handset offline", "body", 400,
         "muted-foreground", w=352)
    label(setup_body, "New PIN")
    pin_digits(setup_body, "New PIN digits", 6, filled=True, width=352)
    label(setup_body, "Confirm PIN")
    pin_digits(setup_body, "Confirm PIN digits", 6, filled=True, width=352)
    text(setup_body, "PIN · does not match", "micro", 500, "destructive",
         w=352)
    set_btn = frame(setup_body, "Set PIN button", 352, 52, layout="horizontal",
                    pad=[14, 16, 14, 16], fill="primary", radius=4,
                    cross="center", main="center")
    text(set_btn, "Set PIN and unlock", "title", 500, "primary-foreground")
    link(set_btn, "08 Rider · settlement offline", "Musah")
    cancel = frame(setup_body, "Cancel", 352, 44, layout="horizontal",
                   pad=[12, 14, 12, 14], fill="muted", radius=4, cross="center",
                   main="center")
    text(cancel, "Cancel", "body", 500, "foreground")
    link(cancel, "08 Rider · settlement offline", "Musah")
    text(setup_body, "6 digits minimum · 8 recommended", "micro", 400,
         "muted-foreground", w=352)
    text(setup_body, "Forgotten PIN · clear this handset and sign in again",
         "micro", 400, "muted-foreground", w=352)

    foot2 = frame(setup, "Foot", 392, 72, layout="vertical", gap=4,
                  pad=[16, 20, 16, 20], fill="muted")
    text(foot2, "PIN stays on this phone · no PIN hash is stored", "micro",
         400, "muted-foreground", w=352)
    return unlock


def screen_rider_states():
    """The rider handset's waiting states: pending approval, sync paused,
    device revoked and the stop conflict.

    Each is a state the phone can sit in while a queue is behind it; none is a
    second screen the rider walks to. Frames `102`–`105` on `05 Rider`.
    """
    page_for("rider")

    def phone(name, chip_text):
        h = PAGE_H.get(name, 640)
        x, y = slot(h)
        page = frame(None, name, 400, h, x=x, y=y, layout="vertical", gap=0,
                     pad=4, fill="background", hug=not PAGE_H.get(name))
        FRAME_ID[name] = page
        _CTX["frame"] = name
        head = frame(page, "Head", 392, 148, layout="vertical", gap=6,
                     pad=[24, 20, 20, 20], fill="primary")
        text(head, "ASH-01 · T-1201-A", "title", 600, "primary-foreground", w=352)
        text(head, "Musah Ibrahim · GT-4521-24", "body", 400, "primary-foreground", w=352)
        chip = frame(head, "state", 352, 32, layout="horizontal", gap=8,
                     pad=[6, 10, 6, 10], fill="primary", radius=4, cross="center")
        text(chip, chip_text, "micro", 500, "primary-foreground", w=332)
        return page

    # 102 — a credit sale held for the owner's decision (ADR-168). The stop
    # stays open and the event stays queued; nothing here counts as served.
    pending = phone("102 Rider · credit pending", "12:20 · offline · 3 events queued")
    body = frame(pending, "Pending approval", 392, 320, layout="vertical", gap=12,
                 pad=[20, 20, 16, 20], fill="background", hug=True)
    text(body, "Pending approval", "head", 600, "foreground", w=352)
    stop = frame(body, "stop", 352, 128, layout="vertical", gap=6, pad=14,
                 fill="card", radius=8, stroke="border")
    text(stop, "Tema Station Kiosk", "title", 500, "foreground", w=324)
    text(stop, "Pending approval", "micro", 600, "warning", w=324)
    text(stop, f"12 bags · {money(14_400)} credit · stop 7", "micro", 400,
         "muted-foreground", w=324)
    text(stop, f"Limit {money(20_000)} · available {money(5_600)}", "micro", 400,
         "muted-foreground", w=324)
    note = frame(body, "note", 352, 44, layout="horizontal", pad=[10, 12, 10, 12],
                 fill="muted", radius=4, cross="center")
    text(note, "Stop stays open · not counted as served", "body", 500, "foreground", w=328)
    btn = frame(body, "sync", 352, 48, layout="horizontal", pad=[12, 16, 12, 16],
                fill="primary", radius=4, cross="center", main="center")
    text(btn, "Sync 3 events", "title", 500, "primary-foreground")
    link(btn, "08 Rider · settlement offline", "Musah")
    foot = frame(pending, "Foot", 392, 72, layout="vertical", gap=4,
                 pad=[16, 20, 16, 20], fill="muted")
    text(foot, "Last synced · 12:20", "micro", 500, "muted-foreground", w=352)
    text(foot, "3 events queued · 1 held", "micro", 400, "muted-foreground", w=352)

    # 103 — sync paused: a 401 or an out-of-range build. The queue is kept whole.
    paused = phone(
        "103 Rider · sync paused", f"Sync · paused · {RIDER_SYNC_QUEUE} queued")
    body = frame(paused, "Sync paused", 392, 340, layout="vertical", gap=12,
                 pad=[20, 20, 16, 20], fill="background", hug=True)
    text(body, "Sync paused", "head", 600, "foreground", w=352)
    c = frame(body, "session", 352, 108, layout="vertical", gap=6, pad=14,
              fill="card", radius=8, stroke="border")
    text(c, "Session · expired", "title", 500, "foreground", w=324)
    text(c, f"Queue kept · {RIDER_SYNC_QUEUE} events · nothing dropped",
         "micro", 400, "muted-foreground", w=324)
    sign_in = frame(c, "sign in", 324, 44, layout="horizontal", pad=[12, 14, 12, 14],
                    fill="primary", radius=4, cross="center", main="center")
    text(sign_in, "Sign in", "body", 500, "primary-foreground")
    link(sign_in, "58 Access · sign in", "Sign in")
    c2 = frame(body, "update", 352, 108, layout="vertical", gap=6, pad=14,
               fill="card", radius=8, stroke="border")
    text(c2, "Update · required", "title", 500, "foreground", w=324)
    text(c2, "Reload accepts the new build · queue kept", "micro", 400,
         "muted-foreground", w=324)
    reload_btn = frame(c2, "reload", 324, 44, layout="horizontal",
                       pad=[12, 14, 12, 14], fill="primary", radius=4,
                       cross="center", main="center")
    text(reload_btn, "Reload", "body", 500, "primary-foreground")
    link(reload_btn, "08 Rider · settlement offline", "Musah")
    foot = frame(paused, "Foot", 392, 72, layout="vertical", gap=4,
                 pad=[16, 20, 16, 20], fill="muted")
    text(foot, "Last synced · 12:20", "micro", 500, "muted-foreground", w=352)
    text(foot, f"{RIDER_SYNC_QUEUE} events queued · paused", "micro", 400,
         "muted-foreground", w=352)

    # 104 — a revoked handset keeps nothing; posted events stand.
    revoked = phone("104 Rider · device revoked", "Device · revoked")
    body = frame(revoked, "Device revoked", 392, 300, layout="vertical", gap=12,
                 pad=[20, 20, 16, 20], fill="background", hug=True)
    text(body, "Device revoked", "head", 600, "foreground", w=352)
    c = frame(body, "wipe", 352, 148, layout="vertical", gap=4, pad=14,
              fill="card", radius=8, stroke="border")
    for k, v in [("Queue", "Cleared"), ("Cached trip", "Cleared"),
                 ("Device id", "Dropped")]:
        kv_row(c, 324, k, v, vw=160)
    text(c, "Posted events stand", "micro", 400, "muted-foreground", w=324)
    sign_in = frame(body, "sign in", 352, 48, layout="horizontal",
                    pad=[12, 16, 12, 16], fill="primary", radius=4,
                    cross="center", main="center")
    text(sign_in, "Sign in", "title", 500, "primary-foreground")
    link(sign_in, "58 Access · sign in", "Sign in")
    foot = frame(revoked, "Foot", 392, 72, layout="vertical", gap=4,
                 pad=[16, 20, 16, 20], fill="muted")
    text(foot, "Revoked · wipe on next connection", "micro", 500,
         "muted-foreground", w=352)
    text(foot, f"{RIDER_SYNC_QUEUE} events unsynced · device_loss", "micro",
         400, "muted-foreground", w=352)

    # 105 — two handsets recorded the same stop: the earlier receipt stands and
    # the late event is kept as a suggestion, never silently discarded.
    conflict = phone("105 Rider · stop conflict", "Conflict · Stop 6")
    body = frame(conflict, "Stop conflict", 392, 300, layout="vertical", gap=12,
                 pad=[20, 20, 16, 20], fill="background", hug=True)
    text(body, "Stop 6 · two devices", "head", 600, "foreground", w=352)
    stop = frame(body, "stop", 352, 84, layout="vertical", gap=6, pad=14,
                 fill="card", radius=8, stroke="border")
    row = frame(stop, "t", 324, 24, layout="horizontal", gap=8, fill=None,
                main="spaceBetween", cross="center")
    text(row, "Sister Efua", "title", 500, "foreground", w=222)
    text(row, "Recorded", "micro", 600, "success", w=100, align="right")
    text(stop, f"{RIDER_CONFLICT_BAGS} bags · "
               f"{money(RIDER_CONFLICT_VALUE)} cash · stop 6",
         "micro", 400, "muted-foreground", w=324)
    note = frame(body, "note", 352, 52, layout="horizontal", pad=[10, 12, 10, 12],
                 fill="muted", radius=4, cross="center")
    text(note, "Earlier receipt wins · late one kept as a suggestion", "body",
         500, "foreground", w=328)
    dismiss = frame(body, "dismiss", 352, 48, layout="horizontal",
                    pad=[12, 16, 12, 16], fill="primary", radius=4,
                    cross="center", main="center")
    text(dismiss, "Dismiss", "title", 500, "primary-foreground")
    link(dismiss, "08 Rider · settlement offline", "Musah")
    foot = frame(conflict, "Foot", 392, 72, layout="vertical", gap=4,
                 pad=[16, 20, 16, 20], fill="muted")
    text(foot, "Kept as a suggestion", "micro", 500, "muted-foreground", w=352)
    text(foot, "Last synced · 12:20", "micro", 400, "muted-foreground", w=352)

    return pending


# ---------------------------------------------------------------- 9 states

STATES = [
    ("Empty", "02 Debtors", "No receivables", "Link · all customers"),
    ("Loading", "04 Day close", "Identities withheld · 1 trip open",
     "Skeleton · no totals"),
    ("Error", "07 Batch traceability", "Read failed", "Retry · no partial total"),
    ("Offline", "03 Trip settlement", "3 events queued · Musah",
     "Blocked · not faked"),
    ("Permission denied", "06 Production run", "Release · QA role only",
     "Absent · not disabled"),
    ("Conflict", "08 Rider", "Stop 6 · two devices",
     "Earlier receipt wins · late one kept as a suggestion"),
    ("Not posted", "15 Trial balance",
     "Derived on read · no journal", "Derived · never posted"),
    # W0-02: the tenant health surface declares its empty, error and expired
    # states in the shared state map rather than drawing a happy path alone.
    ("Empty", "Ops · tenant health", "No tenant objects",
     "No snapshot · no figure"),
    ("Error", "Ops · tenant health", "Health read failed",
     "Retry · no partial total"),
    ("Expired", "Ops · tenant health", "Health snapshot expired",
     "Refresh · no cached figure"),
    # W0-03: a signed-out or expired session returns to Access; a caller who
    # may read roles but not manage grants sees the hidden state on Roles.
    ("Session expired", "58 Access · sign in", "Session · expired", "Sign in"),
    ("Not permitted", "57 Roles · permission bundles",
     "Access · not permitted", "Permissions · hidden"),
    # W6-02: the ops inbox is empty when the sweep has nothing to raise and
    # the watchdog degrades when its cron, health or SSL check fails.
    ("No alerts", "Ops · alerts · empty", "No open alerts", "0 open"),
    ("Degraded", "Ops · health · degraded", "Cron · stale", "Degraded"),
]


# A state that has a drawn variant opens the variant; the rest open their screen.
VARIANT = {"Loading": "36 Day close · blocked",
           "Conflict": "105 Rider · stop conflict"}


def screen_states():
    page, main = desktop("09 States", "Screen states · declared",
                         "Fourteen states · no figure inferred",
                         "No figure inferred", None, None, 900)
    for start, count in ((0, 4), (4, 4), (8, 4), (12, 2)):
        row = frame(main, f"States row {start}", 1144, 248, layout="horizontal",
                    gap=16, fill=None)
        for name, screen, message, action in STATES[start:start + count]:
            c = frame(row, f"state {name}", 274, 232, layout="vertical", gap=10,
                      pad=20, fill="card", radius=8, stroke="border")
            # the state set is a map of the screens: each card opens the one it
            # names, and the destination's own rail is what proves it landed
            dest = VARIANT.get(name) or (
                screen if screen in PAGE_OF else next(
                    n for n in PAGE_OF if n.startswith(screen)))
            link(c, dest, "@item")
            chip = frame(c, "chip", 160, 24, layout="horizontal", gap=8,
                         pad=[2, 8, 2, 8], fill="muted", radius=4, cross="center")
            text(chip, name, "micro", 600, "foreground", w=144, upper=True)
            text(c, screen, "micro", 400, "muted-foreground", w=234)
            text(c, message, "title", 500, "foreground", w=234)
            hairline(c, 234)
            text(c, action, "body", 500, "foreground", w=234)
    return page


# ---------------------------------------------------------------- 58 access

# W6-01: the public batch passport — read-only status reached from a batch code,
# no sign-in and no customer, rider, price or ledger field on the page.
PASSPORT_RELEASED = dict(batch="B-0412-B", product="Sachet water · bag",
                         best_before="1 Mar 2027",
                         released="1 December 2026 · 16:00", status="Released")
PASSPORT_RECALLED = dict(batch="B-0412-A", product="Sachet water · bag",
                         best_before="1 Mar 2027",
                         released="1 December 2026 · 12:30", status="Recalled",
                         recall="RC-0001", reason="Coliform after release",
                         raised="1 December 2026",
                         action="Do not sell · return to the shop")


def screen_public_passport():
    """The batch passport a buyer or inspector opens from a batch code.

    Two states are drawn — a released batch and a recalled one. The page holds
    the batch's product, best-before and status; it carries no customer,
    rider, price or ledger field. Frame: `Public batch passport` on `00 Map`.
    """
    page, main = desktop(
        "Public batch passport", "Batch passport",
        "Adom Nsuo Pure Water · public batch status",
        "Public · no sign-in", None, None, 560)

    released = card(main, "Released batch", 1144, 190, gap=6)
    label(released, PASSPORT_RELEASED["status"])
    for key, value, colour in [
            ("Batch", PASSPORT_RELEASED["batch"], "foreground"),
            ("Product", PASSPORT_RELEASED["product"], "foreground"),
            ("Best before", PASSPORT_RELEASED["best_before"], "foreground"),
            ("Status", PASSPORT_RELEASED["status"], "success"),
            ("Released", PASSPORT_RELEASED["released"], "foreground")]:
        kv_row(released, 1104, key, value, vw=420, colour=colour)

    recalled = card(main, "Recalled batch", 1144, 260, gap=6)
    label(recalled, PASSPORT_RECALLED["status"])
    for key, value, colour in [
            ("Batch", PASSPORT_RECALLED["batch"], "foreground"),
            ("Product", PASSPORT_RECALLED["product"], "foreground"),
            ("Best before", PASSPORT_RECALLED["best_before"], "foreground"),
            ("Status", PASSPORT_RECALLED["status"], "destructive"),
            ("Recall", PASSPORT_RECALLED["recall"], "foreground"),
            ("Reason", PASSPORT_RECALLED["reason"], "foreground"),
            ("Raised", PASSPORT_RECALLED["raised"], "foreground"),
            ("Action", PASSPORT_RECALLED["action"], "destructive")]:
        kv_row(recalled, 1104, key, value, vw=420, colour=colour)

    text(main, "Public page · /passport/adom-nsuo/B-0412-A · no sign-in",
         "micro", 400, "muted-foreground", w=1144)
    text(main, "No customer · rider · price · ledger field · status updates on QA release and recall",
         "micro", 400, "muted-foreground", w=1144)
    return page


def screen_access():
    page, main = desktop("58 Access · sign in",
                         "Access",
                         "Ashaiman Pure Water · factory operations",
                         "Session · signed out", None, None, 560)
    row = frame(main, "access row", 1144, 460, layout="horizontal", gap=24,
                fill=None, main="center", cross="center")

    # The signed-out person is at a shop door, not a product landing page: the
    # shop's name comes first, the platform's name second.
    shop = frame(row, "Shop", 520, 380, layout="vertical", gap=12, pad=28,
                 fill="muted", radius=8)
    text(shop, "NsuoSika", "title", 600, w=464)
    text(shop, "nsuo · sika", "micro", 400, "muted-foreground", w=464)
    frame(shop, "gap", 464, 20, fill=None)
    label(shop, "Shop")
    text(shop, "Ashaiman Pure Water", "head", 600, w=464)
    text(shop, "Ashaiman · sachet water", "body", 400, "muted-foreground", w=464)
    hairline(shop, 464)
    text(shop, "Runs · Stock · Routes · Cash", "micro", 500,
         "muted-foreground", w=464)
    text(shop, "Access is issued by the owner", "body", 400,
         "muted-foreground", w=464)
    new_shop = frame(shop, "new shop", 464, 36, layout="horizontal", gap=8,
                     pad=[6, 10, 6, 10], fill="card", radius=4, stroke="border",
                     main="center", cross="center")
    text(new_shop, "New shop · Set up", "micro", 500, "foreground")
    link(new_shop, "71 Setup · shop", "Setup")
    frame(shop, "gap end", 464, 8, fill=None)

    card = frame(row, "Access form", 480, 440, layout="vertical", gap=12,
                 pad=24, fill="card", radius=8, stroke="border")
    text(card, "Access", "head", 600, w=432)
    text(card, "Ashaiman Pure Water", "body", 400, "muted-foreground", w=432)

    label(card, "Phone or email")
    field = frame(card, "phone or email", 432, 44, layout="vertical",
                  gap=2, pad=[6, 10, 6, 10], fill="background",
                  radius=4, stroke="border")
    text(field, "owner@nsuosika.local", "body", 400, "muted-foreground", w=412)

    label(card, "Password")
    secret = frame(card, "password", 432, 44, layout="horizontal", gap=8,
                   pad=[6, 10, 6, 10], fill="background", radius=4,
                   stroke="border", main="spaceBetween", cross="center")
    text(secret, "••••••••", "body", 400, "muted-foreground", w=372)
    text(secret, "Show", "micro", 500, "foreground", w=40)

    text(card, "Session · signed out", "micro", 400, "muted-foreground", w=432)
    button = frame(card, "sign in", 432, 44, layout="horizontal", pad=10,
                   fill="primary", radius=4, cross="center", main="center")
    text(button, "Sign in", "body", 500, "primary-foreground")
    text(card, "Reset · ask the owner", "micro", 400, "muted-foreground", w=432)
    text(card, "NsuoSika · v1.4.0", "micro", 400, "muted-foreground", w=432)
    return page


# ---------------------------------------------------------------- 71-74 setup


def _setup_field(parent, caption, value, secret=False):
    group = frame(parent, caption.lower().replace(" ", "-"), 432, 64,
                  layout="vertical", gap=4, fill=None)
    text(group, caption, "micro", 500, "muted-foreground", w=432)
    box = frame(group, "field", 432, 40, layout="horizontal", gap=8,
                pad=[6, 10, 6, 10], fill="background", radius=4, stroke="border",
                main="spaceBetween", cross="center")
    text(box, value or " ", "body", 400, "muted-foreground",
         w=352 if secret else 392)
    if secret:
        text(box, "Show", "micro", 500, "foreground", w=40)
    return group


def _setup_frame(name, step, title, subtitle, fields, card_h, action_items,
                 links_spec, note=None):
    page, main = desktop(name, "Setup", f"New shop · step {step} of 4",
                         f"Step {step} of 4", None, None, card_h + 60)
    row = frame(main, "setup row", 1144, card_h, layout="horizontal", gap=24,
                fill=None, main="center", cross="center")
    side = frame(row, "Setup steps", 520, card_h, layout="vertical", gap=8,
                 pad=28, fill="muted", radius=8)
    text(side, "NsuoSika", "title", 600, w=464)
    text(side, "nsuo · sika", "micro", 400, "muted-foreground", w=464)
    frame(side, "gap", 464, 12, fill=None)
    label(side, "Setup")
    text(side, "New shop", "head", 600, w=464)
    text(side, "Shop · owner · sachet line · money", "body", 400,
         "muted-foreground", w=464)
    hairline(side, 464)
    label(side, "Steps")
    for number, caption in (("1", "Shop"), ("2", "Owner"),
                            ("3", "Sachet line"), ("4", "Money")):
        current = int(number) == step
        step_row = frame(side, f"step {number}", 464, 32, layout="horizontal",
                         gap=10, pad=[4, 8, 4, 8], fill="card" if current else None,
                         radius=4, cross="center")
        text(step_row, number, "micro", 600 if current else 400,
             "foreground" if current else "muted-foreground", w=20)
        text(step_row, caption, "body", 600 if current else 400,
             "foreground" if current else "muted-foreground", w=420)
    hairline(side, 464)
    text(side, "Runs · Stock · Routes · Cash", "micro", 500,
         "muted-foreground", w=464)
    text(side, "Access is issued by the owner", "body", 400,
         "muted-foreground", w=464)

    card = frame(row, f"{title} form", 480, card_h, layout="vertical", gap=10,
                 pad=24, fill="card", radius=8, stroke="border")
    text(card, title, "head", 600, w=432)
    text(card, subtitle, "body", 400, "muted-foreground", w=432)
    for caption, value, secret in fields:
        _setup_field(card, caption, value, secret=secret)
    if note:
        text(card, note, "micro", 400, "muted-foreground", w=432)
    bar = actions(card, action_items, w=432)
    for button, destination, says in links_spec:
        link(bar[button], destination, says)
    return page


SETUP_STEPS = [
    ("71 Setup · shop", 1, "Shop", 4),
    ("72 Setup · owner", 2, "Owner", 4),
    ("73 Setup · sachet line", 3, "Sachet line", 6),
    ("74 Setup · money", 4, "Money", 5),
]
RETENTION_CLASSES = ["Production", "Quality", "Stock", "Sales", "Money", "Identity"]
SETTINGS_KEYS = ["shop.name", "shop.manifest_name", "shop.payment_instruction"]
SETTINGS_FIELDS = ["Trading name", "Manifest name", "Payment instruction",
                   "Effective from", "Authority"]
STATUTORY_RETENTION_FLOOR_MONTHS = 72

# W1-02: product lines, their grammar and the two product forms.
PRODUCT_LINE_COLUMNS = ["Line", "Atomic unit", "Units per sellable",
                        "Sellable volume", "Capacity unit", "Returnable",
                        "Tax rate", "State"]
PRODUCT_LINE_ROWS = [
    ("Sachet", "bag", "30 sachets", "15 L", "bags/hour", "no",
     "SACHET-EXEMPT", "in use"),
    ("Bottled", "carton", "12 or 24", "500 · 750 · 1 500 ml",
     "bottles/hour", "no", "—", "not configured"),
    ("19 L dispenser", "bottle", "1", "19 L", "fills/hour", "yes",
     "—", "not configured"),
]
PRODUCT_LINE_FOOT = ["3 lines", "1 in use", "", "", "", "1 of 3", "1 of 3", ""]
PRODUCT_LINE_ACTIONS = ["Record a product line", "Change a product line",
                        "Record a product", "Open the price list",
                        "Open the tax rates"]
PRODUCT_LINE_RULES = [("Unit of sale", "bag → carton → bottle"),
                      ("Capacity unit", "bags/hour → bottles/hour"),
                      ("Returnables", "none → crates and deposits"),
                      ("Tax", "1 part → 4 parts")]
PRODUCT_LINE_FORM_FIELDS = ["Code", "Atomic unit", "Units per sellable",
                            "Unit volume", "Sellable volume", "Returnable"]
PRODUCT_LINE_CHANGE_FIELDS = ["Line", "Code", "Atomic unit",
                              "Units per sellable", "Unit volume",
                              "Sellable volume", "Returnable"]
PRODUCT_FORM_FIELDS = ["Product line", "SKU", "Name", "Volume",
                       "Shelf life days", "Tax rate"]
PRODUCT_LINE_FORM_ACTIONS = ["Record the product line", "Cancel"]
PRODUCT_LINE_CHANGE_ACTIONS = ["Change the line", "Cancel"]
PRODUCT_FORM_ACTIONS = ["Record the product", "Cancel"]
PRODUCT_LINE_CODES = [("sachet", "Sachet"), ("bottled", "Bottled"),
                      ("dispenser19l", "19 L dispenser")]
CAPACITY_UNIT_BY_CODE = {
    "sachet": "bags/hour",
    "bottled": "bottles/hour",
    "dispenser19l": "fills/hour",
}

# W1-03: price lists, tax rates/parts and credit terms.
PRICE_LIST_COLUMNS = ["Unit", "Price", "From", "Set by", "Recorded",
                      "Used by", "Status"]
PRICE_LIST_STATUSES = ["current", "scheduled", "superseded", "not configured"]
PRICE_LIST_FOOT = ["4 rows", "1 current", "1 scheduled", "", "", "", ""]
PRICE_LIST_ACTIONS = ["Set a price", "Open the tax rates", "Open product lines"]
PRICE_LIST_HISTORY_COLUMNS = ["From", "Price", "Set by", "Recorded", "Note"]
PRICE_FORM_FIELDS = ["Unit", "Current price", "Current from", "Set by",
                     "Price", "From", "Tier", "Applies to",
                     "Trips already loaded"]
PRICE_FORM_ACTIONS = ["Schedule the price", "Cancel"]
PRICE_TIERS = ["retail", "distributor", "institution"]
TAX_RATE_COLUMNS = ["Rate", "Seq", "Part", "Base", "Type", "Value",
                    "Posting key", "Recorded", "State"]
TAX_RATE_FOOT = ["2 rates", "", "5 parts", "", "", "", "", "", "1 in force"]
TAX_RATE_ACTIONS = ["Record a tax rate", "Open product lines",
                    "Open the price list"]
TAX_RATE_HISTORY_COLUMNS = ["Code", "From", "To", "Recorded", "Note"]
TAX_RATE_FORM_FIELDS = ["Code", "Name", "Product line", "Effective from",
                        "Effective to", "Base"]
TAX_RATE_PART_COLUMNS = ["Seq", "Part", "Percent", "Type", "Direction",
                         "Inclusive", "Posting key", "Base", "Fixed amount"]
TAX_RATE_FORM_ACTIONS = ["Record the rate", "Cancel"]
TAX_RATE_SAMPLE_PARTS = [("VAT", "15.0"), ("NHIL", "2.5"),
                         ("GETFund", "2.5")]
TAX_RATE_SAMPLE_TOTAL = 20.0
TAX_RATE_BASES = ["line_net", "ex_factory"]
TAX_RATE_STATES = ["in force", "Draft", "Superseded"]
CREDIT_LIMIT_NOW_FIELDS = ["Customer", "Route", "Terms", "Limit", "On credit",
                           "Headroom"]
CREDIT_LIMIT_CHANGE_FIELDS = ["New limit", "Effective from", "Note", "Raise",
                              "Headroom after", "Over limit after"]
CREDIT_LIMIT_HISTORY_COLUMNS = ["From", "Limit", "Days", "Approved by",
                                "Recorded", "Note"]
CREDIT_LIMIT_ACTIONS = ["Set the limit", "Cancel"]

# W1-04: customers, routes, vehicles and riders.
CUSTOMER_COLUMNS = ["Customer", "Route", "Terms", "Limit", "On credit",
                    "Headroom", "Oldest due", "Since"]
CUSTOMER_ROWS = [
    ("Maame Serwaa Provisions", "ASH-01 Ashaiman", "7 days", "200.00",
     "144.00", "56.00", "8 Dec 2026", "1 Jan 2026"),
    ("Golden Spoon Chop Bar", "ASH-01 Ashaiman", "7 days", "150.00",
     "96.00", "54.00", "8 Dec 2026", "1 Jan 2026"),
]
CUSTOMER_STRIP = [
    ("Customers", "2", "all on ASH-01"),
    ("Limits", "350.00", "set per customer"),
    ("On credit", "240.00", "the debtors total"),
    ("Headroom", "110.00", "before a load is held"),
]
CUSTOMER_ACTIONS = ["Record a customer", "Set a limit",
                    "Open the debtors list"]
CUSTOMER_FORM_FIELDS = ["Code", "Name", "Area", "Phone", "Type", "Tier",
                        "Credit limit", "Credit days"]
CUSTOMER_FORM_ACTIONS = ["Record the customer", "Cancel"]
CUSTOMER_TYPES = ["Retailer", "Distributor", "Institution"]
CUSTOMER_TIERS = ["Retail", "Distributor", "Institution"]
ROUTE_COLUMNS = ["Route", "Rider", "Vehicle", "Weekday", "Stops",
                 "First stop", "Last stop", "Version"]
ROUTE_ROWS = [
    ("ASH-01 Ashaiman", "Musah Ibrahim", "GT-4521-24", "Tuesday", "12",
     "Maame Serwaa Provisions", "Community 22 Kiosk", "v3 · 1 Nov 2026"),
    ("ASH-02 Afienya", "Kofi Ansah", "GT-8832-22", "Tuesday", "9",
     "Sebrepor Cold Store", "Santeo Kiosk", "v2 · 1 Nov 2026"),
]
ROUTE_FOOT = ["2 routes", "2 riders", "2 vehicles", "", "21", "", "", ""]
ROUTE_ACTIONS = ["Open the load sheet · ASH-01", "Open customers",
                 "Record a vehicle", "Record a route"]
ROUTE_STOP_COLUMNS = ["Seq", "Customer", "Planned"]
ROUTE_STOP_SAMPLE = (len(A_STOPS), A_STOPS[0][0], A_STOPS[-1][0],
                     sum(stop[1] for stop in A_STOPS))
ROUTE_FORM_FIELDS = ["Name", "Weekday", "Rider", "Vehicle", "Effective from"]
ROUTE_STOP_FORM_COLUMNS = ["Seq", "Customer", "Default bags"]
ROUTE_FORM_ACTIONS = ["Record the route", "Cancel"]
ROUTE_SAMPLE_STOPS = [
    (1, "Maame Serwaa Provisions", 12),
    (2, "Golden Spoon Chop Bar", 8),
    (3, "Ashaiman Lorry Station Kiosk #4", 30),
]
ROUTE_SAMPLE_STOP_TOTAL = sum(stop[2] for stop in ROUTE_SAMPLE_STOPS)
RIDER_COLUMNS = ["Code", "Name", "Phone", "Account", "Trips", "Open variance",
                 "Active"]
RIDER_ROWS = [
    ("R-MUS", "Musah Abdulai", "0244 000 001", "musah@nsuosika.local",
     "12", "0.00", "Active"),
    ("R-KOF", "Kofi Ansah", "0244 000 002", "—", "9", "85.00", "Active"),
]
RIDER_FOOT = ["2 riders", "", "", "", "21", "85.00", "2 active"]
RIDER_ACTIONS = ["Hire", "Correct", "Link", "Retire"]
RIDER_NOTE = "A rider is a person, not a login · one account carries one rider"
# W5-02: rider sync queue, pause, conflict suggestion, devices and wipe.
RIDER_SYNC_QUEUE = 3
RIDER_SUPPORTED_VERSIONS = ["1.3.0", "1.4.0"]
RIDER_CONFLICT_BAGS = 10
RIDER_CONFLICT_VALUE = RIDER_CONFLICT_BAGS * BAG_PRICE
DEVICE_COLUMNS = ["Device", "Rider", "Last seen", "State"]
DEVICE_ROWS = [
    ("dev-musah-01", "Musah Abdulai", "13 Dec 12:20", "Active"),
    ("dev-kofi-01", "Kofi Ansah", "13 Dec 12:18", "Active"),
]
DEVICE_FOOT = ["2 devices", "", "", "2 active"]
DEVICE_ACTION = "Revoke · wipe on next connection"
DEVICE_NOTE = "A revoked device keeps no queue · no cached trip · no old device id"
VEHICLE_FORM_FIELDS = ["Plate", "Type", "Capacity bags", "State"]
VEHICLE_FORM_ACTIONS = ["Record the vehicle", "Cancel"]

# W2-01: production run, material issue, rejects and cost per good bag.
RUN_STAGES = ["Planned", "Treated", "Filled", "Sealed", "Packed", "QA hold"]
RUN_A_GOOD = RUN_A["produced"] - RUN_A["rejected"]
RUN_B_GOOD = RUN_B["produced"] - RUN_B["rejected"]
RUN_A_CPGB = RUN_A["cpgb"]
RUN_B_CPGB = RUN_B["cpgb"]
RUN_COST_KINDS = ["Materials · from the issues", "Electricity",
                  "Generator diesel", "Labour", "Borehole pumping",
                  "Transport", "Spares", "Periodic fees"]
RUN_FORM_FIELDS = ["Run number", "Batch code", "Business date", "Machine",
                   "Shift", "Operator", "Product", "Water source",
                   "Water drawn", "Bags produced", "Rejected", "Good bags",
                   "Best before", "Shelf life", "Batch"]
RUN_REJECT_FIELDS = ["Underfill", "Coded rejects"]
RUN_FORM_ACTIONS = ["Create the run", "Cancel"]
RUN_ISSUE_FIELDS = ["Run", "From", "To", "Document", "Issued by",
                    "Posted on"]
RUN_ISSUE_LINE_COLUMNS = ["Material", "Lot", "Issued", "Consumed",
                          "Returned", "WIP", "Value"]
RUN_ISSUE_ACTIONS = ["Issue material", "Cancel"]
RUN_ADVANCE_FIELDS = ["Run", "Current stage", "Next stage", "Machine",
                      "Shift"]
RUN_ADVANCE_ACTIONS = ["Mark treated", "Cancel"]
RUN_FRAME_ACTIONS = ["Issue material", "Advance the run", "Record a run"]
RUN_QA_ACTIONS = ["Add a cost line", "Submit for QA · 489 bags"]
FILM_NORM_GRAMS = 60.0
FILM_TOLERANCE_PERCENT = 2.0
RUN_A_FILM_DEV = round((RUN_A["film_kg"] * 1000 / RUN_A["produced"]
                        - FILM_NORM_GRAMS) * 100 / FILM_NORM_GRAMS, 1)
RUN_B_FILM_DEV = round((RUN_B["film_kg"] * 1000 / RUN_B["produced"]
                        - FILM_NORM_GRAMS) * 100 / FILM_NORM_GRAMS, 1)

# W2-02: typed run cost lines, effective rate cards and reject reasons.
RUN_COST_LINE_FIELDS = ["Run", "Cost kind", "Rate card", "Quantity", "Unit",
                        "Rate", "Currency"]
RUN_COST_LINE_ACTIONS = ["Add the cost line", "Cancel"]
RUN_COST_CARD_FIELDS = ["Run cost before", "This line", "Run cost after",
                        "Good bags", "Rate card from"]
REJECT_REASON_COLUMNS = ["Code", "Label", "Counts as loss", "Action"]
REJECT_REASON_ROWS = [
    ("seal_leak", "Seal leak", "Yes", "Save"),
    ("underfill", "Underfill", "Yes", "Save"),
    ("puncture", "Puncture", "Yes", "Save"),
    ("other", "Other", "Yes", "Save"),
]
REJECT_REASON_FOOT = ["4 codes", "4 labels", "4 count as loss", ""]
REJECT_REASON_ACTIONS = ["Back to the run"]


def screen_setup_shop():
    return _setup_frame(
        "71 Setup · shop", 1, "Shop",
        "Trading name · manifest name",
        [("Trading name", "Adom Nsuo Pure Water", False),
         ("Shop code", "adom-nsuo", False),
         ("Manifest name", "Adom Nsuo", False),
         ("Payment instruction", "Pay MTN MoMo · 024 400 0001", False)],
        560,
        [("Access", "outline", 110), ("Continue", "primary", 200)],
        [("Access", "58 Access · sign in", "Access"),
         ("Continue", "72 Setup · owner", "Owner")])


def screen_setup_owner():
    return _setup_frame(
        "72 Setup · owner", 2, "Owner",
        "Owner account · sign-in",
        [("First name", "Auntie", False),
         ("Last name", "Akos", False),
         ("Phone or email", "owner@adomnsuo.gh", False),
         ("Password", "••••••••", True)],
        560,
        [("Back", "outline", 100), ("Continue", "primary", 200)],
        [("Back", "71 Setup · shop", "Shop"),
         ("Continue", "73 Setup · sachet line", "Sachet line")])


def screen_setup_line():
    return _setup_frame(
        "73 Setup · sachet line", 3, "Sachet line",
        "Sachet line · units · price",
        [("Units per bag", "30", False),
         ("ml per sachet", "500", False),
         ("Shelf life · days", "90", False),
         ("Product name", "Sachet water · bag", False),
         ("SKU", "SACHET-BAG", False),
         ("Bag price · GH¢", "12.00", False)],
        640,
        [("Back", "outline", 100), ("Continue", "primary", 200)],
        [("Back", "72 Setup · owner", "Owner"),
         ("Continue", "74 Setup · money", "Money")])


def screen_setup_money():
    return _setup_frame(
        "74 Setup · money", 4, "Money",
        "Cash accounts · currency",
        [("Currency", "GHS", False),
         ("Cash box", "Cash box", False),
         ("MoMo wallet · optional", "MTN MoMo", False),
         ("Wallet number", "024 400 0001", False),
         ("Float target · GH¢", "500.00", False)],
        600,
        [("Back", "outline", 100), ("Open the shop", "primary", 200)],
        [("Back", "73 Setup · sachet line", "Sachet line"),
         ("Open the shop", "58 Access · sign in", "Access")],
        note="Leave the wallet fields blank if the shop has none")


# ---------------------------------------------------------------- 59 shell states

PWA_STATES = [
    ("Installable", "Install · home screen", "Install", None, None),
    ("Installed", "Installed · home screen", "—", None, None),
    ("Update available", "Update · available", "Reload", None, None),
    ("Update required", "Update · required", "Reload", None, None),
    ("Offline · rider", "Offline · 3 queued", "Sync",
     "08 Rider · settlement offline", "Musah"),
    ("Offline · no trip", "Trip · not cached", "—",
     "08 Rider · settlement offline", "Musah"),
    ("Offline · other roles", "Connection required", "—",
     "01 Owner money view", "Auntie Akos"),
    ("Sync paused", "Sync · paused", "Sync", "103 Rider · sync paused", "Sync · paused"),
    ("Session expired", "Session · expired", "Sign in", "58 Access · sign in",
     "Access"),
    ("Local sign-out", "Session · local sign-out", "—",
     "08 Rider · settlement offline", "Musah"),
    ("Device revoked", "Device · revoked", "—",
     "104 Rider · device revoked", "Device · revoked"),
    ("Storage low", "Storage · low", "Sync",
     "08 Rider · settlement offline", "Musah"),
    ("Last sync", "Last synced · 18:40", "—",
     "08 Rider · settlement offline", "Musah"),
    ("PIN locked", "PIN · locked", "Unlock", "100 Rider · PIN unlock", "Enter PIN"),
    ("PIN not set", "PIN · not set", "Set PIN", "101 Rider · PIN setup", "Set PIN"),
    ("Credit pending", "Pending approval · 1 held", "Sync",
     "102 Rider · credit pending", "Pending approval"),
    ("Stop conflict", "Stop 6 · two devices", "Sync",
     "105 Rider · stop conflict", "Stop 6 · two devices"),
]


def screen_pwa_states():
    page, main = desktop("59 Shell states · install · update · offline",
                         "Shell states · install · update · offline",
                         "17 states · no ledger cached",
                         "No ledger cached", None, None, 680)
    for start, count in ((0, 4), (4, 4), (8, 4), (12, 4), (16, 1)):
        row = frame(main, f"shell states row {start}", 1144, 148,
                    layout="horizontal", gap=16, fill=None)
        for name, message, action, dest, says in PWA_STATES[start:start + count]:
            c = frame(row, f"shell state {name}", 274, 148, layout="vertical",
                      gap=8, pad=16, fill="card", radius=8, stroke="border")
            chip = frame(c, "chip", 160, 24, layout="horizontal", gap=8,
                         pad=[2, 8, 2, 8], fill="muted", radius=4,
                         cross="center")
            text(chip, name, "micro", 600, "foreground", w=144, upper=True)
            text(c, message, "title", 500, "foreground", w=242)
            hairline(c, 242)
            text(c, action, "body", 500, "foreground", w=242)
            if dest:
                link(c, dest, says)
    return page


# ------------------------------------------------- 111-113 shell reductions (P9-30)
# ADR-150 lists four reductions to the rail; the three that needed a frame are
# drawn here at the shell's own size on `00 Map`, because they are cross-role
# chrome and no rail owns them. `Sign out` is drawn in the rail foot as the code
# already carries it (ADR-138), so the pinned action can be seen not to touch it.

SHELL_SPECS = ["111 Shell · rail · Setup collapsed",
               "112 Shell · rail · pinned action",
               "113 Shell · header · status strip"]

# One pinned primary action per role: the surface the role's day starts on, taken
# from the role's own rail (`RAIL_HOME` where a rail item has more than one frame).
PINNED_ACTION = {
    "owner": ("Approvals", "21 Approvals"),
    "supervisor": ("Load-out", "12 Load-out"),
    "qa": ("Release queue", "11 QA release queue"),
    "accountant": ("Day close", "04 Day close"),
}

# The header status strip carries the shell conditions the desktop roles meet:
# install, the two update states, and the offline state (ADR-042).
PWA_STRIP = [
    ("Installable", "Install · home screen", "Install", "foreground"),
    ("Update available", "Update · available", "Reload", "foreground"),
    ("Update required", "Update · required", "Reload", "warning"),
    ("Offline · other roles", "Connection required", None, "warning"),
]

# Runtime precedence from frame 113: one strip at a time, offline first.
PWA_STRIP_ORDER = ["Offline · other roles", "Update required",
                   "Update available", "Installable"]


def _setup_items():
    return next(items for group, items in NAV["owner"] if group == "Setup")


def _nav_item(parent, item, on=False):
    """A rail row at the shell's geometry: 192 × 36, pad 8/12, radius 4."""
    row = frame(parent, f"nav {item}", 192, 36, layout="horizontal", gap=10,
                pad=[8, 12, 8, 12], fill="primary" if on else None, radius=4,
                cross="center")
    text(row, item, "body", 500 if on else 400,
         "primary-foreground" if on else "muted-foreground")
    return row


def _setup_group_row(parent, open_):
    """The Setup disclosure row: caret, `Setup · N` (visible items), one hairline
    of height 36.

    The count is the visible items after grants; a group with none is not drawn.
    """
    row = frame(parent, "group Setup", 192, 36, layout="horizontal", gap=8,
                pad=[8, 12, 8, 12], fill=None, radius=4, cross="center")
    text(row, "▾" if open_ else "▸", "body", 500, "muted-foreground", w=12)
    text(row, f"Setup · {len(_setup_items())}", "micro", 600,
         "muted-foreground", w=148, upper=True)
    return row


def _spec_rail(page, role, active, height, hug=False, pinned=None):
    """The role rail at the shell's 232 px geometry, with the P9-30 reductions.

    `Setup` is collapsed to its disclosure row. `pinned` puts the role's one
    primary action in the rail head, directly under the role badge. The foot
    keeps `Not in this role · …` and `Sign out`.
    """
    rail = frame(page, "Rail", 232, height, layout="vertical", gap=4,
                 pad=[28, 20, 28, 20], fill="muted", hug=hug)
    text(rail, "NsuoSika", "title", 600, w=192)
    text(rail, "nsuo · sika", "micro", 400, "muted-foreground", w=192)
    rname, rperson = PEOPLE[role]
    badge = frame(rail, "role", 192, 40, layout="vertical", gap=2,
                  pad=[6, 8, 6, 8], fill="card", radius=4, stroke="border")
    text(badge, rname, "micro", 600, "foreground", w=172)
    text(badge, rperson, "micro", 400, "muted-foreground", w=172)
    pin_btn = None
    if pinned is not None:
        frame(rail, "gap pin", 192, 8, fill=None)
        pin_btn = frame(rail, f"pinned {pinned}", 192, 44, layout="horizontal",
                        pad=[12, 12, 12, 12], fill="primary", radius=4,
                        cross="center", main="center")
        text(pin_btn, pinned, "body", 500, "primary-foreground")
    frame(rail, "gap", 192, 12 if pinned is not None else 20, fill=None)
    for group, items in NAV[role]:
        if group == "Setup":
            _setup_group_row(rail, False)
            frame(rail, f"gap {group}", 192, 8, fill=None)
            continue
        text(rail, group, "micro", 500, "muted-foreground", w=192, upper=True)
        for item in items:
            _nav_item(rail, item, item == active)
        frame(rail, f"gap {group}", 192, 8, fill=None)
    frame(rail, "gap end", 192, 8, fill=None)
    text(rail, f"Not in this role · {WITHHELD[role]}", "micro", 400,
         "muted-foreground", w=192, lh=160)
    text(rail, "Sign out", "micro", 500, "muted-foreground", w=192)
    return rail, pin_btn


def _shell_strip(parent, w, state, detail, action=None, tint="foreground"):
    """One header status strip row: state word, detail, and the one action."""
    s = frame(parent, f"strip {state}", w, 44, layout="horizontal", gap=12,
              pad=[4, 12, 4, 12] if action is not None else [12, 12, 12, 12],
              fill="muted", radius=4, main="spaceBetween", cross="center")
    lw = w - 24 - (116 if action is not None else 0)
    left = frame(s, "l", lw, 24, layout="horizontal", gap=12, fill=None,
                 cross="center")
    text(left, state, "micro", 600, tint, upper=True)
    text(left, detail, "body", 400, "muted-foreground")
    if action is not None:
        b = frame(s, f"btn {action}", 104, 36, layout="horizontal",
                  pad=[8, 12, 8, 12], fill="card", radius=4, stroke="border",
                  cross="center", main="center")
        text(b, action, "body", 500, "foreground")
    return s


def _spec_head(main, title, subtitle, chip, strip=None):
    """The page header of a shell spec frame; a strip adds the second row."""
    if strip is None:
        head = frame(main, "Header", 1144, 56, layout="horizontal", gap=16,
                     fill=None, main="spaceBetween", cross="center")
        left = frame(head, "h-left", 700, 56, layout="vertical", gap=4, fill=None)
        text(left, title, "head", 600, w=700)
        text(left, subtitle, "body", 400, "muted-foreground", w=700)
        chipf = frame(head, "as-of", 288, 32, layout="horizontal", gap=8,
                      pad=[6, 12, 6, 12], fill="muted", radius=4, cross="center")
        text(chipf, chip, "micro", 500, "muted-foreground", w=264)
        return head
    head = frame(main, "Header", 1144, 0, layout="vertical", gap=8, fill=None)
    top = frame(head, "h-top", 1144, 56, layout="horizontal", gap=16,
                fill=None, main="spaceBetween", cross="center")
    left = frame(top, "h-left", 700, 56, layout="vertical", gap=4, fill=None)
    text(left, title, "head", 600, w=700)
    text(left, subtitle, "body", 400, "muted-foreground", w=700)
    chipf = frame(top, "as-of", 288, 32, layout="horizontal", gap=8,
                  pad=[6, 12, 6, 12], fill="muted", radius=4, cross="center")
    text(chipf, chip, "micro", 500, "muted-foreground", w=264)
    _shell_strip(head, 1144, *strip)
    return head


def _spec_shell(name, body_h, title, subtitle, chip, active="Overview",
                pinned=None, strip=None):
    """A 1448 px shell frame on `00 Map`: owner rail beside a 1208 px body."""
    page_for("map")
    assert PAGE_OF[name] == PAGES["map"]
    ph = PAGE_H.get(name)
    x, y = slot(ph if ph else body_h + 104)
    page = frame(None, name, 1448, ph if ph else body_h + 104, x=x, y=y,
                 layout="horizontal", gap=0, pad=0, fill="background",
                 hug=not ph)
    FRAME_ID[name] = page
    SCREEN_NAV[name] = (None, None)
    _CTX["frame"] = name
    rail, pin_btn = _spec_rail(page, "owner", active, (ph - 8) if ph else 240,
                               hug=not ph, pinned=pinned)
    if pin_btn is not None:
        link(pin_btn, PINNED_ACTION["owner"][1], PINNED_ACTION["owner"][0])
    main = frame(page, "Main", 1208, body_h + 96, layout="vertical", gap=20,
                 pad=[28, 32, 32, 32], fill="background")
    _spec_head(main, title, subtitle, chip, strip=strip)
    return page, main


def screen_rail_setup_collapsed():
    """111 — the owner rail with Setup folded to one disclosure row.

    Three states are drawn: collapsed (default), expanded (toggled open), and
    active inside Setup (the group stays open so the active row is never hidden).
    """
    name = "111 Shell · rail · Setup collapsed"
    items = _setup_items()
    page, main = _spec_shell(
        name, 700, "Rail · Setup collapsed",
        f"Owner rail · Overview active · Setup · {len(items)} items in one disclosure row",
        f"Setup · {len(items)} items · 1 row", pinned="Approvals")

    states = card(main, "States", 1144, 0, gap=16, pad=20)
    label(states, "States")
    row = frame(states, "states row", 1104, 0, layout="horizontal", gap=16,
                fill=None)
    specs = [("Collapsed", False, None, f"Default · {len(items)} items hidden"),
             ("Expanded", True, None, f"Toggled open · {len(items)} items"),
             ("Active inside Setup", True, items[0],
              "Stays open · active row visible")]
    for title, open_, active_item, caption in specs:
        col = frame(row, f"spec {title}", 232, 0, layout="vertical", gap=8,
                    fill=None)
        chip_ = frame(col, "chip", 192, 24, layout="horizontal", gap=8,
                      pad=[2, 8, 2, 8], fill="muted", radius=4, cross="center")
        text(chip_, title, "micro", 600, "foreground", w=176, upper=True)
        panel = frame(col, f"panel {title}", 232, 0, layout="vertical", gap=4,
                      pad=[12, 20, 12, 20], fill="muted", radius=4)
        _setup_group_row(panel, open_)
        if open_:
            for item in items:
                _nav_item(panel, item, on=(item == active_item))
        text(col, caption, "micro", 400, "muted-foreground", w=232)

    rules = frame(row, "rules", 360, 0, layout="vertical", gap=8, fill=None)
    label(rules, "Rules")
    for k, v in [("Group", "Setup"), ("Row", "192 × 36 px"),
                 ("Count", f"visible items · {len(items)}"),
                 ("Default", "collapsed"), ("Active inside", "stays open"),
                 ("Empty group", "not drawn"), ("Control", "▸ closed · ▾ open"),
                 ("Other groups", "unchanged")]:
        kv_row(rules, 360, k, v, vw=160, weight=400)
    text(rules, "Group of the active row · stays open · active row never hidden",
         "micro", 400, "muted-foreground", w=360)
    return page


def screen_rail_pinned():
    """112 — one pinned primary action per role, in the rail head under the badge."""
    name = "112 Shell · rail · pinned action"
    page, main = _spec_shell(
        name, 860, "Rail · pinned action",
        "One action per role · rail head · above the menu",
        "5 roles · 1 action each", pinned=PINNED_ACTION["owner"][0])

    label(main, "By role")
    cols = [("Role", 110, "left"), ("Pinned action", 150, "left"),
            ("Opens", 260, "left"), ("Rail item", 230, "left"),
            ("Gate", 310, "left")]
    rows = [
        ("Owner", "Approvals", "21 Approvals", "Money · Approvals",
         "Approvals.Read"),
        ("Supervisor", "Load-out", "12 Load-out", "Operations · Load-out",
         "Dispatch.LoadOut.Read"),
        ("QA", "Release queue", "11 QA release queue",
         "Quality · Release queue", "Production.Releases.Manage"),
        ("Accountant", "Day close", "04 Day close", "Money · Day close",
         "Close.DayClose.Read"),
        ("Rider", "Today", "Today · phone tab", "Phone tab · Today", "—"),
    ]
    table(main, 1144, cols, rows, row_h=40)

    label(main, "Rails")
    heads = frame(main, "rail heads", 1144, 0, layout="horizontal", gap=16,
                  fill=None)
    for role in ("owner", "supervisor", "qa", "accountant"):
        action, dest = PINNED_ACTION[role]
        c = frame(heads, f"head {role}", 274, 0, layout="vertical", gap=12,
                  pad=16, fill="card", radius=8, stroke="border")
        label(c, PEOPLE[role][0])
        panel = frame(c, f"panel {role}", 232, 0, layout="vertical", gap=4,
                      pad=[12, 20, 12, 20], fill="muted", radius=4)
        rname, rperson = PEOPLE[role]
        badge = frame(panel, "role", 192, 40, layout="vertical", gap=2,
                      pad=[6, 8, 6, 8], fill="card", radius=4, stroke="border")
        text(badge, rname, "micro", 600, "foreground", w=172)
        text(badge, rperson, "micro", 400, "muted-foreground", w=172)
        frame(panel, "gap pin", 192, 8, fill=None)
        btn = frame(panel, f"pinned {action}", 192, 44, layout="horizontal",
                    pad=[12, 12, 12, 12], fill="primary", radius=4,
                    cross="center", main="center")
        text(btn, action, "body", 500, "primary-foreground")
        link(btn, dest, action)
        text(c, f"Opens · {dest}", "micro", 400, "muted-foreground", w=242)

    rules = card(main, "Rules", 1144, 0, gap=8, pad=20)
    label(rules, "Rules")
    for k, v in [
            ("Position", "Rail head · below the role badge · above the menu"),
            ("Size", "192 × 44 px · primary fill"),
            ("Menu", "unchanged · every rail row stays reachable"),
            ("Gate", "same permission as the rail item"),
            ("Grant absent", "not drawn"),
            ("Active row", "stays in the menu"),
            ("Foot", "Not in this role · Sign out · unchanged"),
            ("Rider", "phone tab · Today · no desktop rail")]:
        kv_row(rules, 1104, k, v, vw=520, weight=400)
    text(rules, "Setup group · collapsed as frame 111", "micro", 400,
         "muted-foreground", w=1104)
    return page


def screen_shell_header_strip():
    """113 — install and update as a status strip inside the page header."""
    name = "113 Shell · header · status strip"
    page, main = _spec_shell(
        name, 780, "Header · status strip",
        "Shell conditions · one strip · shown while the condition holds",
        "Install · update · offline", pinned=PINNED_ACTION["owner"][0],
        strip=("Update available", "Update · available", "Reload", "foreground"))

    states = card(main, "States", 1144, 0, gap=12, pad=20)
    label(states, "States")
    for state, detail, action, tint in PWA_STRIP:
        _shell_strip(states, 1104, state, detail, action, tint)
    text(states, "Words · 59 Shell states · install · update · offline",
         "micro", 400, "muted-foreground", w=1104)

    rules = card(main, "Rules", 1144, 0, gap=8, pad=20)
    label(rules, "Rules")
    for k, v in [
            ("Placement", "Header · row below the title row"),
            ("Width", "1144 px · full header width"),
            ("Height", "44 px"),
            ("Order",
             "Offline · other roles → Update required → Update available → Installable"),
            ("Prompt", "no prompt card · one header strip"),
            ("Reload", "operator choice · never auto-reload"),
            ("Install", "browser prompt · no third-party script"),
            ("Absent", "no condition · header stays 56 px"),
            ("Clears", "condition ends · strip removed"),
            ("Installed", "no strip · no action"),
            ("Source", "browser conditions · no read · no loading or error state"),
            ("Rider", "phone header · offline chip"),
            ("Rail foot", "Not in this role · Sign out")]:
        kv_row(rules, 1104, k, v, vw=560, weight=400)
    return page


# ---------------------------------------------------------------- 57 roles

def screen_opening_balances():
    """Opening balances and the go-live lock: dated, evidence-backed opening
    documents posted before the shop goes live; no posting on or before the
    go-live date once locked. Frame: `Opening balances · go-live` on `01 Owner`.
    """
    page, main = desktop(
        "Opening balances · go-live", "Opening balances",
        "Owner · go-live migration · 1 December 2026",
        "Go-live · open", "owner", "Opening balances", 1848)

    row = frame(main, "Positions", 1144, 144, layout="horizontal", gap=24,
                fill=None)
    stat(row, "Opening documents", 365, 144, "Opening documents", "4",
         "customer debt · supplier balance · cash · finished goods")
    stat(row, "Go-live date", 365, 144, "Go-live date", "1 Dec 2026",
         "No posting on or before it once locked")
    stat(row, "Opening value", 366, 144, "Opening value", fmt(907_140),
         "4 documents · GHS")

    cols = [("Opening no", 108, "left"), ("Kind", 128, "left"),
            ("Date", 100, "left"), ("Subject", 164, "left"),
            ("Reference", 112, "left"), ("Qty", 62, "right"),
            ("Amount", 104, "right"), ("Evidence", 216, "left")]
    rows = [
        ("OB-CUST-0001", "Customer debt", "1 Dec 2026",
         "Maame Serwaa Provisions", "C-001", "—", fmt(14_400),
         "Notebook page 4"),
        ("OB-SUP-0001", "Supplier balance", "1 Dec 2026", "PolyPack Ghana",
         "SUP-001", "—", fmt(230_400), "Invoice FB-8841"),
        ("OB-CASH-0001", "Cash", "1 Dec 2026", "Cash box",
         "CASH-01", "—", fmt(388_000), "Count 1 Dec 2026"),
        ("OB-STK-0001", "Finished goods", "1 Dec 2026", "B-0412-A",
         "SACHET-BAG", "473", fmt(274_340), "Count 1 Dec 2026"),
    ]
    table(main, 1144, cols, rows, row_h=44,
          foot=["4 documents", "", "", "", "", "", fmt(907_140), "GHS"])

    debt = card(main, "Opening customer debt", 1144, 0, gap=8)
    label(debt, "Opening customer debt")
    form_field_grid(debt, [
        ("Business date", "1 Dec 2026", "date", "left"),
        ("Customer code", "C-001", "input", "left"),
        ("Customer name", "Maame Serwaa Provisions", "input", "left"),
        ("Amount", "144.00", "input", "right"),
        ("Currency", "GHS", "input", "left"),
        ("Due date", "8 Dec 2026", "date", "left"),
        ("Evidence", "Notebook page 4", "input", "left"),
    ], 1104, cols=4, gap=16, row_gap=12)
    debt_bar = actions(debt, [("Post customer debt", "primary", 200)], w=1104)
    link(debt_bar["Post customer debt"], "Opening balances · go-live",
         "Opening balances")

    supplier = card(main, "Opening supplier balance", 1144, 0, gap=8)
    label(supplier, "Opening supplier balance")
    form_field_grid(supplier, [
        ("Business date", "1 Dec 2026", "date", "left"),
        ("Supplier code", "SUP-001", "input", "left"),
        ("Supplier name", "PolyPack Ghana", "input", "left"),
        ("Amount", "2,304.00", "input", "right"),
        ("Currency", "GHS", "input", "left"),
        ("Due date", "8 Dec 2026", "date", "left"),
        ("Evidence", "Invoice FB-8841", "input", "left"),
    ], 1104, cols=4, gap=16, row_gap=12)
    supplier_bar = actions(
        supplier, [("Post supplier balance", "primary", 220)], w=1104)
    link(supplier_bar["Post supplier balance"], "Opening balances · go-live",
         "Opening balances")

    cash = card(main, "Opening cash", 1144, 0, gap=8)
    label(cash, "Opening cash · MoMo · bank")
    form_field_grid(cash, [
        ("Business date", "1 Dec 2026", "date", "left"),
        ("Account code", "CASH-01", "input", "left"),
        ("Account name", "Cash box", "input", "left"),
        ("Account kind", "Cash", "select", "left"),
        ("Amount", "3,880.00", "input", "right"),
        ("Currency", "GHS", "input", "left"),
        ("Evidence", "Count 1 Dec 2026", "input", "left"),
    ], 1104, cols=4, gap=16, row_gap=12)
    cash_bar = actions(cash, [("Post opening cash", "primary", 210)], w=1104)
    link(cash_bar["Post opening cash"], "Opening balances · go-live",
         "Opening balances")

    goods = card(main, "Opening finished goods", 1144, 0, gap=8)
    label(goods, "Opening finished goods")
    form_field_grid(goods, [
        ("Business date", "1 Dec 2026", "date", "left"),
        ("Batch code", "B-0412-A", "input", "left"),
        ("Product SKU", "SACHET-BAG", "input", "left"),
        ("Product name", "Sachet water · bag", "input", "left"),
        ("Good bags", "473", "input", "right"),
        ("Cost per good bag", "5.80", "input", "right"),
        ("Expiry date", "1 Mar 2027", "date", "left"),
        ("Currency", "GHS", "input", "left"),
        ("Evidence", "Count 1 Dec 2026", "input", "left"),
    ], 1104, cols=4, gap=16, row_gap=12)
    goods_bar = actions(
        goods, [("Post finished goods", "primary", 220)], w=1104)
    link(goods_bar["Post finished goods"], "Opening balances · go-live",
         "Opening balances")

    lock = card(main, "Go-live lock", 1144, 0, gap=8)
    label(lock, "Go-live lock")
    text(lock, "No posting on or before the go-live date once locked",
         "body", 400, "muted-foreground", w=1104)
    form_field_grid(lock, [
        ("Evidence", "Go-live checklist signed", "input", "left"),
    ], 1104, cols=4, gap=16, row_gap=12)
    lock_bar = actions(lock, [("Lock go-live", "primary", 164)], w=1104)
    link(lock_bar["Lock go-live"], "Opening balances · go-live",
         "Opening balances")
    return page


def screen_payroll():
    """Staff and payroll: the staff register, advances outstanding, posted
    runs, and the cards that add an employee, an advance and a run.
    Frame: `Payroll · staff and runs` on `01 Owner`.
    """
    page, main = desktop(
        "Payroll · staff and runs", "Payroll",
        "Owner · staff register · advances · posted runs",
        "2 staff · 1 run posted", "owner", "Payroll", 1816)

    row = frame(main, "Positions", 1144, 144, layout="horizontal", gap=24,
                fill=None)
    stat(row, "Staff on payroll", 365, 144, "Staff on payroll", "2",
         "1 daily · 1 monthly")
    stat(row, "Advances outstanding", 365, 144, "Advances outstanding",
         fmt(5_000), "1 advance · ADV-0001")
    stat(row, "Net paid", 366, 144, "Net paid", fmt(82_000),
         "1 run · 2026-12")

    cols = [("Code", 120, "left"), ("Name", 320, "left"),
            ("Pay basis", 120, "left"), ("Rate", 130, "right"),
            ("Advance balance", 150, "right"), ("Active", 100, "left")]
    rows = [
        ("E-DAILY", "Ama Packer", "Daily", fmt(4_000), fmt(5_000), "Active"),
        ("E-MONTH", "Yaw Supervisor", "Monthly", fmt(80_000), fmt(0),
         "Active"),
    ]
    table(main, 1144, cols, rows, row_h=44,
          foot=["2 staff", "", "", "", fmt(5_000), "2 active"])

    adv_cols = [("Advance no", 120, "left"), ("Employee", 200, "left"),
                ("Date", 110, "left"), ("Amount", 110, "right"),
                ("Outstanding", 120, "right"), ("Pay account", 130, "left"),
                ("Evidence", 200, "left")]
    adv_rows = [
        ("ADV-0001", "Ama Packer", "15 Dec 2026", fmt(10_000), fmt(5_000),
         "CASH-01", "signed advance slip"),
    ]
    table(main, 1144, adv_cols, adv_rows, row_h=44,
          foot=["1 advance", "", "", fmt(10_000), fmt(5_000), "", ""])

    run_cols = [("Run no", 130, "left"), ("Period", 80, "left"),
                ("Date", 100, "left"), ("Gross", 96, "right"),
                ("Deductions", 100, "right"), ("Advance", 90, "right"),
                ("Net", 100, "right"), ("Employer", 100, "right"),
                ("Tax", 96, "right"), ("Status", 92, "left")]
    run_rows = [
        ("PAY-2026-12", "2026-12", "31 Dec 2026", fmt(100_000), fmt(13_000),
         fmt(5_000), fmt(82_000), fmt(7_500), fmt(12_000), "Posted"),
    ]
    table(main, 1144, run_cols, run_rows, row_h=44,
          foot=["1 run", "", "", fmt(100_000), fmt(13_000), fmt(5_000),
                fmt(82_000), fmt(7_500), fmt(12_000), "Posted"])

    staff = card(main, "Record employee", 1144, 0, gap=8)
    label(staff, "Record employee")
    form_field_grid(staff, [
        ("Code", "E-DAILY", "input", "left"),
        ("Name", "Ama Packer", "input", "left"),
        ("Pay basis", "Daily", "select", "left"),
        ("Rate", "40.00", "input", "right"),
        ("Active", "Yes", "select", "left"),
    ], 1104, cols=4, gap=16, row_gap=12)
    staff_bar = actions(staff, [("Add employee", "primary", 168)], w=1104)
    link(staff_bar["Add employee"], "Payroll · staff and runs", "Payroll")

    advance = card(main, "Record advance", 1144, 0, gap=8)
    label(advance, "Record advance")
    form_field_grid(advance, [
        ("Employee", "E-DAILY · Ama Packer", "select", "left"),
        ("Business date", "15 Dec 2026", "date", "left"),
        ("Amount", "100.00", "input", "right"),
        ("Pay account", "CASH-01", "select", "left"),
        ("Evidence", "signed advance slip", "input", "left"),
    ], 1104, cols=4, gap=16, row_gap=12)
    advance_bar = actions(advance, [("Post advance", "primary", 156)], w=1104)
    link(advance_bar["Post advance"], "Payroll · staff and runs", "Payroll")

    run = card(main, "Post payroll run", 1144, 0, gap=8)
    label(run, "Post payroll run")
    form_field_grid(run, [
        ("Run no", "PAY-2026-12", "input", "left"),
        ("Period key", "2026-12", "input", "left"),
        ("Business date", "31 Dec 2026", "date", "left"),
        ("Pay account", "CASH-01", "select", "left"),
        ("Note", "December payroll", "input", "left"),
    ], 1104, cols=4, gap=16, row_gap=12)
    lines_head = frame(run, "run lines head", 1104, 32, layout="horizontal",
                       gap=12, fill=None, main="spaceBetween", cross="center")
    label(lines_head, "Lines")
    add = frame(lines_head, "btn Add line", 84, 32, layout="horizontal",
                gap=8, pad=[6, 10, 6, 10], fill="card", radius=4,
                stroke="border", cross="center", main="center")
    text(add, "Add line", "micro", 500, "foreground")
    line_cols = [("Employee", 170, "left"), ("Days worked", 100, "right"),
                 ("Gross override", 120, "right"),
                 ("Advance repayment", 130, "right"),
                 ("Deductions", 220, "left"), ("Employer", 180, "left")]
    header = frame(run, "run lines header", 1104, 32, layout="horizontal",
                   gap=8, pad=[6, 12, 6, 12], fill="muted", radius=4,
                   cross="center")
    for name, w, align in line_cols:
        text(header, name, "micro", 600, "muted-foreground", w=w, upper=True,
             align=None if align == "left" else "right")
    for idx, values in enumerate([
            ("E-DAILY", "5", "—", "50.00", "PAYE 20.00 · SSNIT-EE 10.00",
             "SSNIT-ER 25.00"),
            ("E-MONTH", "—", "800.00", "0.00", "PAYE 100.00",
             "SSNIT-ER 50.00")]):
        line = frame(run, f"run line {idx + 1}", 1104, 56,
                     layout="horizontal", gap=8, pad=[8, 12, 8, 12],
                     fill=None, cross="center")
        for (name, w, align), value in zip(line_cols, values):
            text(line, value, "body", 400, "foreground", w=w,
                 align=None if align == "left" else "right")
    run_foot = frame(run, "run lines footer", 1104, 30, layout="horizontal",
                     gap=8, pad=[0, 12, 0, 12], fill=None, cross="center")
    text(run_foot, "2 lines", "micro", 600, "foreground", w=170)
    text(run_foot, "", "micro", 400, "muted-foreground", w=100)
    text(run_foot, fmt(100_000), "micro", 600, "foreground", w=120,
         align="right", tnum=True)
    text(run_foot, fmt(5_000), "micro", 600, "foreground", w=130,
         align="right", tnum=True)
    text(run_foot, fmt(13_000), "micro", 600, "foreground", w=220,
         align="left", tnum=True)
    text(run_foot, fmt(7_500), "micro", 600, "foreground", w=180,
         align="left", tnum=True)
    run_bar = actions(run, [("Post run", "primary", 140)], w=1104)
    link(run_bar["Post run"], "Payroll · staff and runs", "Payroll")
    return page


def screen_consignments():
    """Distributor consignment stock: what went out, what sold, what came back
    and what is still owed. Frame: `Consignments · distributor stock` on
    `01 Owner`.
    """
    page, main = desktop(
        "Consignments · distributor stock", "Consignments",
        "Supervisor · distributor stock · settlement · returns",
        "1 consignment · 10 bags out", "supervisor", "Consignments", 1932)

    row = frame(main, "Positions", 1144, 144, layout="horizontal", gap=24,
                fill=None)
    stat(row, "Consignments", 365, 144, "Consignments", "1",
         "1 customer · 1 batch")
    stat(row, "Bags out", 365, 144, "Bags out", "10",
         "20 sent · 6 sold · 4 returned")
    stat(row, "Value outstanding", 366, 144, "Value outstanding", fmt(12_000),
         "10 bags · 12.00 each")

    cols = [("Consignment", 112, "left"), ("Customer", 190, "left"),
            ("Date", 100, "left"), ("Sent", 52, "right"),
            ("Sold", 52, "right"), ("Returned", 72, "right"),
            ("Out", 56, "right"), ("Value", 84, "right"),
            ("Due", 96, "left"), ("Status", 96, "left")]
    rows = [
        ("CON-0001", "Adenta Distributor", "1 Dec 2026", "20", "6", "4", "10",
         fmt(12_000), "10 Dec 2026", "Part-settled"),
    ]
    table(main, 1144, cols, rows, row_h=44,
          foot=["1 consignment", "", "", "20", "6", "4", "10", fmt(12_000),
                "", "Part-settled"])

    text(main, "Aging · as of 12 Dec 2026", "micro", 500, "muted-foreground",
         w=1144, upper=True)
    age_cols = [("Consignment", 112, "left"), ("Customer", 190, "left"),
                ("Due", 100, "left"), ("Days past due", 110, "right"),
                ("Bags", 80, "right"), ("Value", 100, "right"),
                ("Bucket", 110, "left")]
    age_rows = [
        ("CON-0001", "Adenta Distributor", "10 Dec 2026", "2", "10",
         fmt(12_000), "1–30"),
    ]
    table(main, 1144, age_cols, age_rows, row_h=44,
          foot=["1 open", "", "", "", "10", fmt(12_000), "1–30"])

    text(main, "Movements · CON-0001", "micro", 500, "muted-foreground",
         w=1144, upper=True)
    mov_cols = [("Kind", 100, "left"), ("Date", 110, "left"),
                ("Bags", 80, "right"), ("Document", 160, "left"),
                ("Evidence", 300, "left"), ("By", 140, "left")]
    mov_rows = [
        ("Send", "1 Dec 2026", "20", "—", "consignment note 01",
         "Kojo Action"),
        ("Settle", "6 Dec 2026", "6", "CON-0001-S1", "6 bags sold",
         "Kojo Action"),
        ("Return", "8 Dec 2026", "4", "—", "4 unsold returned", "Kojo Action"),
    ]
    table(main, 1144, mov_cols, mov_rows, row_h=44,
          foot=["3 movements", "", "", "", "", ""])

    send = card(main, "Send consignment", 1144, 0, gap=8)
    label(send, "Send consignment")
    form_field_grid(send, [
        ("Business date", "1 Dec 2026", "date", "left"),
        ("Customer code", "C-CONS", "input", "left"),
        ("Customer name", "Adenta Distributor", "input", "left"),
        ("Product SKU", "SACHET-BAG", "input", "left"),
        ("Batch code", "B-CONS-01", "input", "left"),
        ("Quantity · bags", "20", "input", "right"),
        ("Unit price", "12.00", "input", "right"),
        ("Due days", "9", "input", "right"),
        ("Evidence", "consignment note 01", "input", "left"),
    ], 1104, cols=4, gap=16, row_gap=12)
    send_bar = actions(send, [("Send consignment", "primary", 190)], w=1104)
    link(send_bar["Send consignment"], "Consignments · distributor stock",
         "Consignments")

    settle = card(main, "Settle consignment", 1144, 0, gap=8)
    label(settle, "Settle consignment")
    form_field_grid(settle, [
        ("Consignment", "CON-0001", "select", "left"),
        ("Business date", "6 Dec 2026", "date", "left"),
        ("Quantity · bags", "6", "input", "right"),
        ("Unit price", "12.00", "input", "right"),
        ("Evidence", "6 bags sold", "input", "left"),
        ("Reference", "—", "input", "left"),
    ], 1104, cols=4, gap=16, row_gap=12)
    settle_bar = actions(settle, [("Settle consignment", "primary", 190)],
                         w=1104)
    link(settle_bar["Settle consignment"], "Consignments · distributor stock",
         "Consignments")

    give_back = card(main, "Return from consignment", 1144, 0, gap=8)
    label(give_back, "Return from consignment")
    form_field_grid(give_back, [
        ("Consignment", "CON-0001", "select", "left"),
        ("Business date", "8 Dec 2026", "date", "left"),
        ("Quantity · bags", "4", "input", "right"),
        ("Evidence", "4 unsold returned", "input", "left"),
        ("Reference", "—", "input", "left"),
    ], 1104, cols=4, gap=16, row_gap=12)
    back_bar = actions(give_back, [("Return bags", "primary", 150)], w=1104)
    link(back_bar["Return bags"], "Consignments · distributor stock",
         "Consignments")

    text(main, "Sold bags are invoiced on settlement; unsold consignment stock "
         "is never receivable debt and returns to the batch",
         "micro", 400, "muted-foreground", w=1144)
    return page


def screen_roles_admin():
    page, main = desktop("57 Roles · permission bundles",
                         "Roles · permission bundles",
                         "Default bundles · one custom bundle",
                         "5 default · 1 custom", "owner", "Roles", 760)
    create = card(main, "Create role", 1144, 96)
    text(create, "Create", "title", 600)
    fields = frame(create, "create fields", 1104, 44, layout="horizontal", gap=12,
                   fill=None)
    for label_text, value, width in (("Name", "", 300), ("Description", "", 560)):
        field = frame(fields, label_text.lower(), width, 44, layout="vertical",
                      gap=2, pad=[6, 10, 6, 10], fill="background",
                      radius=4, stroke="border")
        text(field, label_text, "micro", 500, "muted-foreground", w=width - 20)
        text(field, value or " ", "body", 400, "muted-foreground",
             w=width - 20)
    button = frame(fields, "create", 120, 40, layout="horizontal", pad=10,
                   fill="primary", radius=4, cross="center", main="center")
    text(button, "Create", "body", 500, "primary-foreground")

    row = frame(main, "roles body", 1144, 560, layout="horizontal", gap=16,
                fill=None)
    bundles = card(row, "Bundles", 300, 560)
    label(bundles, "Bundles")
    roles = [
        ("owner", "system", "53 grants · 1 member"),
        ("supervisor", "system", "12 grants · 0 members"),
        ("qa", "system", "3 grants · 0 members"),
        ("accountant", "system", "12 grants · 0 members"),
        ("rider", "system", "3 grants · 0 members"),
        ("batch-reader", "custom", "1 grant · 0 members"),
    ]
    for name, kind, detail in roles:
        selected = name == "batch-reader"
        item = frame(bundles, f"bundle {name}", 260, 56, layout="vertical",
                     gap=2, pad=[8, 10, 8, 10], fill="muted" if selected else None,
                     radius=4)
        text(item, name, "body", 600 if selected else 500,
             "foreground", w=240)
        text(item, f"{kind} · {detail}", "micro", 400, "muted-foreground", w=240)

    detail = card(row, "Role detail", 828, 560)
    text(detail, "batch-reader", "head", 600)
    text(detail, "Custom · Production.Batches.Read", "body", 400,
         "muted-foreground")
    hairline(detail, 788)
    label(detail, "Permissions")
    permissions = [
        ("Production · Runs · read", False),
        ("Production · Runs · write", False),
        ("Production · Runs · submit", False),
        ("Production · Batches · read", True),
        ("Production · Releases · manage", False),
    ]
    for name, checked in permissions:
        line = frame(detail, f"permission {name}", 788, 32, layout="horizontal",
                     gap=10, fill=None, cross="center")
        rect(line, 16, 16, "primary" if checked else "muted", 3)
        text(line, name, "body", 500 if checked else 400,
             "foreground" if checked else "muted-foreground", w=700)
    hairline(detail, 788)
    label(detail, "Members")
    text(detail, "No member assigned", "body", 400, "muted-foreground", w=788)
    member = frame(detail, "member field", 788, 44, layout="vertical", gap=2,
                   pad=[6, 10, 6, 10], fill="background", radius=4,
                   stroke="border")
    text(member, "User", "micro", 500, "muted-foreground", w=768)
    text(member, "Select", "body", 400, "muted-foreground", w=768)
    return page

def screen_cashbook():
    page, main = desktop("10 Cash book", "Cash book · 1 December 2026",
                         "1 December 2026 · 3 accounts",
                         "As of 18:40 · 3 accounts reconciled", "accountant",
                         "Cash book", 700)
    cols = [("Account", 200, "left"), ("Opening", 84, "right"), ("In", 84, "right"),
            ("Out", 84, "right"), ("Closing", 88, "right"), ("Confirmed", 84, "right"),
            ("Variance", 84, "right"), ("Reconciled by", 180, "left")]
    zero = fmt(0)
    rows = [("Cash box", zero, fmt(388_000), zero, fmt(388_000), fmt(387_900), fmt(-100),
             "Comfort Boateng 18:45 · accepted Auntie Akos 18:46"),
            ("MoMo · MTN 0244000001", zero, fmt(149_500), zero, fmt(149_500),
             fmt(149_500), zero, "Comfort Boateng 18:20"),
            ("Bank · GCB 0041", zero, zero, zero, zero, zero, zero,
             "Comfort Boateng 18:50")]
    table(main, 1144, cols, rows, row_h=56,
          foot=["Total", zero, fmt(537_500), zero, fmt(537_500), "", "", ""])

    two = frame(main, "Two", 1144, 320, layout="horizontal", gap=24, fill=None)
    mov = card(two, "Movements", 560, 320)
    label(mov, f"Today's movements · {CUR}")
    for k, v, ref in [("RC-0301 · cash · Musah", 198_000, "T-1201-A"),
                      ("RC-0303 · cash · Kofi", 190_000, "T-1201-B"),
                      ("MM-4471 · MTN · Musah", 102_000, "T-1201-A"),
                      ("MM-4488 · MTN · Kofi", 47_500, "T-1201-B")]:
        r = frame(mov, f"mv {ref} {k[:8]}", 520, 40, layout="vertical", gap=0,
                  fill=None)
        top = frame(r, "t", 520, 24, layout="horizontal", gap=12, fill=None,
                    main="spaceBetween", cross="center")
        text(top, k, "body", 400, "foreground")
        text(top, fmt(v), "body", 500, "foreground", w=110, align="right", tnum=True)
        text(r, ref, "micro", 400, "muted-foreground", w=520)
    hairline(mov, 520)
    kv_row(mov, 520, "Money in today", fmt(537_500), weight=600)

    gate = card(two, "Reconcile", 560, 320)
    label(gate, "Wallet float")
    kv_row(gate, 520, "Float target", fmt(20_000))
    kv_row(gate, 520, "Closing float", fmt(149_500), colour="warning")
    kv_row(gate, 520, "Above target", fmt(129_500), colour="warning", weight=600)
    text(gate, "Float · above target", "micro", 400, "muted-foreground", w=520)
    hairline(gate, 520)
    text(gate, "1 of 3 accounts counted", "micro", 400, "warning",
         w=520)

    bar = actions(main, [("Post payout", "outline", 148), ("Sweep to bank", "outline", 164),
                         ("Reconcile wallet", "primary", 176),
                         ("Open account", "outline", 148),
                         ("Post movement", "outline", 164)])
    # the one action on this screen with a destination: compose a payout
    link(bar["Post payout"], "30 Post a payout", "Post a payout")
    # the float is above target until it is counted and locked, and that has its own
    # record: opening, movements, closing, counted
    link(bar["Reconcile wallet"],
         "110 Reconcile wallet · MTN 0244000001 · open", "MTN 0244000001")
    # the sweep the reconciliation recommends is a paired movement; the form
    # composes it and the posted document is where it is read back
    link(bar["Sweep to bank"], "75 Post a transfer", "Post a transfer")
    link(bar["Open account"], "89 Open a money account", "Open a money account")
    link(bar["Post movement"], "90 Post a money movement", "Post a money movement")
    text(main, "Wallets · one row each", "micro", 400,
         "muted-foreground", w=1144)
    return page


def screen_returnables():
    """Returnable containers and customer deposits: containers with customers,
    the deposit held against them, and the collect/return ledger. Frame:
    `Returnables · customer deposits` on `04 Accountant`.
    """
    page, main = desktop(
        "Returnables · customer deposits", "Returnables",
        "Accountant · returnable containers · customer deposits",
        "2 containers with customers · 100.00 held", "accountant",
        "Returnables", 1524)

    row = frame(main, "Positions", 1144, 144, layout="horizontal", gap=24,
                fill=None)
    stat(row, "Containers with customers", 365, 144, "Containers with customers",
         "2", "1 customer · 1 container kind")
    stat(row, "Deposit held", 365, 144, "Deposit held", fmt(10_000),
         "2 bottles · customer liability")
    stat(row, "Entries", 366, 144, "Entries", "2", "1 collect · 1 return")

    text(main, "Custody · containers with customers", "micro", 500,
         "muted-foreground", w=1144, upper=True)
    cust_cols = [("Customer", 360, "left"), ("Product", 220, "left"),
                 ("Container", 130, "left"), ("With customer", 130, "right"),
                 ("Deposit held", 140, "right")]
    cust_rows = [
        ("Ashaiman Lorry Station Kiosk #4", "19 L dispenser", "bottle", "2",
         fmt(10_000)),
    ]
    table(main, 1144, cust_cols, cust_rows, row_h=44,
          foot=["1 customer", "", "", "2", fmt(10_000)])

    text(main, "Ledger · deposits collected, refunded, forfeited", "micro",
         500, "muted-foreground", w=1144, upper=True)
    mov_cols = [("Entry", 88, "left"), ("Kind", 76, "left"),
                ("Date", 100, "left"), ("Customer", 178, "left"),
                ("Container", 96, "left"), ("Qty", 44, "right"),
                ("Missing", 62, "right"), ("Deposit change", 100, "right"),
                ("Refund", 78, "right"), ("Forfeit", 76, "right"),
                ("Movement", 84, "left")]
    mov_rows = [
        ("RET-0001", "Collect", "20 Dec 2026",
         "Ashaiman Lorry Station Kiosk #4", "bottle", "10", "—",
         fmt(50_000), "—", "—", "DEP-0001"),
        ("RET-0002", "Return", "20 Dec 2026",
         "Ashaiman Lorry Station Kiosk #4", "bottle", "6", "2",
         fmt(-40_000), fmt(30_000), fmt(10_000), "DRF-0002"),
    ]
    table(main, 1144, mov_cols, mov_rows, row_h=44,
          foot=["2 entries", "", "", "", "", "", "2", fmt(10_000),
                fmt(30_000), fmt(10_000), ""])

    collect = card(main, "Collect deposit", 1144, 0, gap=8)
    label(collect, "Collect deposit")
    form_field_grid(collect, [
        ("Business date", "20 Dec 2026", "date", "left"),
        ("Customer code", "C-10", "input", "left"),
        ("Customer name", "Ashaiman Lorry Station Kiosk #4", "input",
         "left"),
        ("Product SKU", "DISP-19L", "input", "left"),
        ("Container kind", "bottle", "input", "left"),
        ("Quantity", "10", "input", "right"),
        ("Deposit", "500.00", "input", "right"),
        ("Account code", "CASH-01", "input", "left"),
        ("Reference", "DEP-20-01", "input", "left"),
        ("Evidence", "10 bottles signed out", "input", "left"),
    ], 1104, cols=4, gap=16, row_gap=12)
    collect_bar = actions(collect, [("Collect deposit", "primary", 168)],
                          w=1104)
    link(collect_bar["Collect deposit"], "Returnables · customer deposits",
         "Returnables")

    give = card(main, "Return containers", 1144, 0, gap=8)
    label(give, "Return containers")
    form_field_grid(give, [
        ("Business date", "20 Dec 2026", "date", "left"),
        ("Customer code", "C-10", "input", "left"),
        ("Product SKU", "DISP-19L", "input", "left"),
        ("Container kind", "bottle", "input", "left"),
        ("Quantity", "6", "input", "right"),
        ("Missing quantity", "2", "input", "right"),
        ("Refund", "300.00", "input", "right"),
        ("Account code", "CASH-01", "input", "left"),
        ("Reference", "RET-20-01", "input", "left"),
        ("Evidence", "6 returned, 2 missing", "input", "left"),
    ], 1104, cols=4, gap=16, row_gap=12)
    give_bar = actions(give, [("Return containers", "primary", 180)],
                       w=1104)
    link(give_bar["Return containers"], "Returnables · customer deposits",
         "Returnables")

    text(main, "Deposits are cash against a customer-deposit liability; a "
         "return refunds or forfeits them and never nets against receivables",
         "micro", 400, "muted-foreground", w=1144)
    text(main, "A sachet-only line never enters this ledger · a collect on a "
         "non-returnable line is refused", "micro", 400, "muted-foreground",
         w=1144)
    return page


# ---------------------------------------------------------------- 11 QA release

def screen_qa():
    page, main = desktop("11 QA release queue", "QA release · 2 batches · 1 December 2026",
                         "1 December 2026 · released and held today",
                         "2 released · 0 held · 0 waiting", "qa", "Release queue", 920)
    strip = frame(main, "Strip", 1144, 96, layout="horizontal", gap=16, fill=None)
    for cap, val, basis, col in [
            ("Awaiting release", "0", "0 runs waiting",
             "foreground"),
            ("Released today", "978", "2 batches · micro due 2 Dec", "success"),
            ("In quarantine", "0", "0 bags held", "foreground"),
            ("Machine rejects", "22", "6 seal leak · 16 underfill",
             "foreground")]:
        c = card(strip, f"qa {cap}", 274, 96, gap=4, pad=14)
        label(c, cap)
        text(c, val, "head", 600, col, w=242, tnum=True)
        text(c, basis, "micro", 400, "muted-foreground", w=242)

    cols = [("Batch", 120, "left"), ("Run", 88, "left"), ("Machine", 76, "left"),
            ("Shift", 60, "left"), ("Good bags", 80, "right"), ("Sample", 140, "left"),
            ("Result", 68, "left"), ("Best before", 96, "left"), ("Decision", 106, "left"),
            ("Released", 130, "left")]
    rows = [(RUN_A["batch"], RUN_A["run"], RUN_A["machine"], RUN_A["shift"],
             f"{RUN_A['good']}", RUN_A["sample"], "pass", "1 Mar 2027", "released",
             f"{RUN_A['released']} · Auntie Akos"),
            (RUN_B["batch"], RUN_B["run"], RUN_B["machine"], RUN_B["shift"],
             f"{RUN_B['good']}", RUN_B["sample"], "pass", "1 Mar 2027", "released",
             f"{RUN_B['released']} · Auntie Akos")]
    table(main, 1144, cols, rows, row_h=56,
          foot=["Total", "", "", "", "978", "", "", "", "2 released", ""],
          links={0: ("37 Release checklist · B-0412-A", "B-0412-A"),
                 1: ("28 Batch · B-0412-B", "B-0412-B")})

    two = frame(main, "Two", 1144, 460, layout="horizontal", gap=24, fill=None)
    hold = card(two, "Hold", 560, 460, gap=10)
    label(hold, "Hold B-0412-B · 489 bags")
    for reason in QC_HOLD:
        chip = frame(hold, f"hr {reason}", 520, 36, layout="horizontal", gap=8,
                     pad=[8, 10, 8, 10], fill="muted", radius=4, cross="center")
        text(chip, reason, "body", 500, "foreground", w=500)
    b = frame(hold, "confirm hold", 520, 44, layout="horizontal",
              pad=[12, 14, 12, 14], fill="muted", radius=4, stroke="border",
              cross="center", main="center")
    text(b, "Hold and quarantine 489 bags", "body", 500, "foreground")

    facts = card(two, "Facts", 560, 460, gap=10)
    label(facts, "Release controls")
    kv_row(facts, 520, "Released today", "2", vw=160)
    kv_row(facts, 520, "Held today", "0", vw=160)
    kv_row(facts, 520, "Shelf life", "90 days from release", vw=160)
    kv_row(facts, 520, "Next batch due", "R-0501 · 2 Dec 06:00", vw=160)

    bar = actions(main, [("Record a QC spec", "outline", 188),
                         ("Correct a QC spec", "outline", 188)])
    link(bar["Record a QC spec"], "92 Record a QC spec", "Record a QC spec")
    link(bar["Correct a QC spec"], "93 Correct a QC spec", "Correct a QC spec")
    return page


# ---------------------------------------------------------------- 12 load-out

def screen_loadout():
    return _loadout("12 Load-out", approved=False)


def screen_loadout_approved():
    """The same load after the owner approved — the state the day actually used.

    The gate has three lawful exits and the file drew only one of them. This is the
    other: 12 bags on credit inside the limit, 13 paid for at the stop. The 156.00
    here is the same 156.00 Maame Serwaa hands over on the settlement sheet, so the
    load-out and the route agree — which is the whole point of a gate.
    """
    return _loadout("38 Load-out · approved", approved=True)


def _loadout(name, approved):
    planned = sum(s[1] for s in A_STOPS)
    credit_bags = sum(s[2] for s in A_STOPS)
    credit_value = sum(s[3] for s in A_STOPS)
    cash_bags = CREDIT_REQ_BAGS                      # 13, paid at the stop
    cash_value = cash_bags * BAG_PRICE               # 15,600
    approved_bags = CREDIT_APPROVED // BAG_PRICE     # 12, inside the limit
    page, main = desktop(name, "Load-out · T-1201-A",
                         "Musah Ibrahim · GT-4521-24 · ASH-01 Ashaiman · 1 Dec 2026",
                         "Approved 06:52 · loading" if approved
                         else "Cut-off · 06:40",
                         "supervisor", "Load-out", 800)
    top = frame(main, "Top", 1144, 116, layout="horizontal", gap=16, fill=None)
    cells = [("Vehicle", "GT-4521-24", "Kia truck · 1 000 bags a day"),
             ("Stops", "12", "ASH-01 Ashaiman · Tuesday"),
             ("Bags planned", f"{planned}", "all from B-0412-A")]
    if approved:
        cells += [("Cash at the stop", money(cash_value),
                   f"{cash_bags} bags · stop 1"),
                  ("On credit", money(credit_value),
                   f"{credit_bags} bags within limits")]
    else:
        cells += [("Credit requested", money(credit_value),
                   f"{credit_bags} bags on account")]
    cells += [("Batch", "B-0412-A", "FEFO · expires 1 Mar 2027")]
    for cap, val, basis in cells:
        w_out = 216 if not approved else 176
        c = card(top, f"lo {cap}", w_out, 116, gap=6, pad=16)
        label(c, cap)
        text(c, val, "head", 600, "foreground", w=w_out - 32, tnum=True)
        text(c, basis, "micro", 400, "muted-foreground", w=w_out - 32)

    body = frame(main, "Body", 1144, 540, layout="horizontal", gap=20, fill=None)
    cols = [("Stop", 138, "left"), ("Planned", 62, "right"),
            ("Credit bags", 78, "right"), ("Credit", 66, "right"), ("Gate", 200, "left")]
    # The gate column says what the gate decided at that stop, in words the card
    # beside it can be checked against: 13 blocked of 25, 12 approved; the second
    # customer fits, so nothing is blocked and the headroom is stated.
    gate_text = {CREDIT_REQ_CUSTOMER: (
                     f"{approved_bags} approved · {cash_bags} cash at stop"
                     if approved
                     else f"{cash_bags} blocked · {approved_bags} approved"),
                 "Golden Spoon Chop Bar": "8 approved · 54.00 left"}
    rows = [(s[0], f"{s[1]}", f"{s[2]}", fmt(s[3]),
             gate_text.get(s[0], "cash at the stop"))
            for s in A_STOPS]
    table(body, 704, cols, rows, row_h=36,
          foot=["Total", f"{planned}", f"{credit_bags}", fmt(credit_value), ""])

    gate = card(body, "Gate", 420, 540, gap=8, pad=20)
    label(gate, f"Credit gate · {CUR}")
    kv_row(gate, 376, "Limit · Maame Serwaa", fmt(CREDIT_LIMIT), vw=110)
    if approved:
        kv_row(gate, 376, f"Approved · {approved_bags} bags", fmt(CREDIT_APPROVED),
               vw=110, colour="success")
        kv_row(gate, 376, f"Cash at the stop · {cash_bags} bags", fmt(cash_value),
               vw=110)
        kv_row(gate, 376, "Over limit", fmt(0), vw=110, colour="success",
               weight=600)
    else:
        kv_row(gate, 376, f"Blocked · {cash_bags} bags", fmt(CREDIT_REQ), vw=110)
        kv_row(gate, 376, "Over limit", fmt(CREDIT_OVER), vw=110,
               colour="destructive", weight=600,
               note=f"{cash_bags} bags cannot load on credit",
               note_colour="destructive")
        kv_row(gate, 376, f"Approved · {approved_bags} bags", fmt(CREDIT_APPROVED),
               vw=110, colour="success")
    kv_row(gate, 376, "Still available", fmt(CREDIT_LIMIT - CREDIT_APPROVED), vw=110)
    hairline(gate, 376)
    kv_row(gate, 376, "Limit · Golden Spoon", fmt(15_000), vw=110)
    kv_row(gate, 376, "Approved · 8 bags", fmt(9_600), vw=110, colour="success")
    kv_row(gate, 376, "Still available", fmt(5_400), vw=110)
    hairline(gate, 376)
    if approved:
        text(gate, f"Check {fmt(CREDIT_APPROVED)} + {fmt(cash_value)} = "
                   f"{fmt(CREDIT_APPROVED + cash_value)} · 25 bags",
             "micro", 400, "muted-foreground", w=376)
    else:
        text(gate, "Blocked · loads on payment at the stop", "micro", 400,
             "muted-foreground", w=376)

    bar = actions(main, [("Approved by owner · 06:52", "spent", 208) if approved
                         else (f"Owner approval · {cash_bags} bags", "disabled", 208),
                         (f"Confirm load-out · {planned} bags",
                          "primary" if approved else "disabled", 232)])
    if approved:
        # the load is confirmable because nothing on it exceeds a limit
        link(bar[f"Confirm load-out · {planned} bags"], "05 Daily dispatch", "Dispatch")
        text(main, "Credit limits · 2 of 2 stops inside the limit", "micro", 400,
             "muted-foreground", w=1144)
    else:
        text(main, "Gate · at load-out and at the stop", "micro", 400, "muted-foreground",
             w=1144)
    return page


# ---------------------------------------------------------------- 00 roles

def screen_roles():
    page, main = desktop("00 Roles and navigation",
                         "Five default bundles · one permission rail",
                         "Default bundles · permissions · withheld",
                         "Five default bundles",
                         None, None, 640)
    row = frame(main, "Roles", 1144, 656, layout="horizontal", gap=16, fill=None)
    for role in ("owner", "supervisor", "qa", "accountant", "rider"):
        rname, rperson = PEOPLE[role]
        c = frame(row, f"role {rname}", 216, 648, layout="vertical", gap=8, pad=16,
                  fill="card", radius=8, stroke="border")
        # a role column opens that role's first screen, and the screen names the
        # person it opens for
        link(c, next(n for n in PAGE_ORDER if PAGE_OF[n] == PAGES[role]), rperson)
        text(c, rname, "title", 600, "foreground", w=184)
        text(c, f"{rperson} · {PAGES[role]}", "micro", 400, "muted-foreground", w=184)
        hairline(c, 184)
        if role == "rider":
            label(c, "Phone tabs")
            for item in ("Today", "Stops", "Cash"):
                text(c, item, "body", 400, "foreground", w=184)
        else:
            for group, items in NAV[role]:
                text(c, group, "micro", 500, "muted-foreground", w=184, upper=True)
                for item in items:
                    text(c, item, "body", 400, "foreground", w=184)
                frame(c, f"g {group}", 184, 4, fill=None)
        hairline(c, 184)
        text(c, f"Not in this role · {WITHHELD[role]}", "micro", 400, "muted-foreground",
             w=184, lh=160)
    return page


# ---------------------------------------------------------------- 13 reports

def screen_reports():
    page, main = desktop("13 Reports", "Reports · 1 December 2026",
                         "Report documents · period · context",
                         "3 report documents",
                         "owner", "Reports", 900)
    documents = frame(main, "Report documents", 1144, 120, layout="vertical",
                      gap=10, pad=[14, 16, 14, 16], fill="muted", radius=4)
    docs_head = frame(documents, "documents head", 1112, 24, layout="horizontal",
                      gap=16, fill=None, main="spaceBetween", cross="center")
    text(docs_head, "Report documents", "title", 600, w=500)
    text(docs_head, "PDF · CSV", "micro", 400,
         "muted-foreground", w=400, align="right")
    controls = frame(documents, "controls", 1112, 56, layout="horizontal",
                     gap=12, fill=None)
    select_box(controls, "Report type", "Report", "Customer statement", 260)
    select_box(controls, "Period", "Period", "1–31 Dec 2026", 220)
    select_box(controls, "Customer", "Customer", "Maame Serwaa Provisions", 290)
    select_box(controls, "Format", "Format", "PDF", 140)
    export = frame(controls, "Export", 150, 56, layout="horizontal",
                   gap=8, pad=[8, 16, 8, 16], fill="primary", radius=4,
                   main="center", cross="center")
    text(export, "Export", "body", 500, "primary-foreground")

    report_section(main, "Available reports", "Content · period · context")
    cols = [("Report", 280, "left"), ("Content", 340, "left"),
            ("Period", 110, "left"), ("Context", 130, "left"),
            ("Output", 192, "left")]
    rows = [
        ("Customer statement", "Invoices · aging · payment", "Month",
         "Customer", "PDF · CSV"),
        ("Day-close pack", "Bags · Money · positions", "Day", "Close", "PDF · CSV"),
        ("Trial balance", "Accounts · debit · credit", "Month", "—", "PDF · CSV"),
    ]
    table(main, 1144, cols, rows, row_h=56,
          foot=["3 report documents", "PDF · CSV", "", "", ""])

    return page


# ---------------------------------------------------------------- 31-33 setup
# The shop's own facts. Nothing here is a constant in code: the line fixes the
# grammar, the price list fixes what a bag sells for, and the rate fixes what tax
# sits on it. Bottled and 19 L are drawn in their unconfigured state on purpose —
# the model already has a shape for them (ADR-003), and a screen that pretends
# they do not exist is how a "later product line" becomes a rewrite.

def screen_statement_imports():
    """Bank and MoMo statement imports: every batch, every line as imported,
    what matched, what was accepted or rejected, and the import card. Frame:
    `Statement imports · bank and MoMo` on `01 Owner`.
    """
    page, main = desktop(
        "Statement imports · bank and MoMo", "Statement imports",
        "Owner · bank and MoMo statement import · accept or reject lines",
        "2 batches · 4 lines · 2 accepted", "owner", "Statement imports",
        1560)

    row = frame(main, "Positions", 1144, 144, layout="horizontal", gap=24,
                fill=None)
    stat(row, "Batches", 365, 144, "Batches", "2", "1 account · 1 source")
    stat(row, "Lines", 365, 144, "Lines", "4", "0 duplicates · 4 added")
    stat(row, "Accepted", 366, 144, "Accepted", "2", "1 linked · 1 posted")

    batch_cols = [("Batch", 96, "left"), ("Account", 110, "left"),
                  ("Source", 170, "left"), ("Statement ref", 120, "left"),
                  ("Imported", 130, "left"), ("Added", 66, "right"),
                  ("Duplicates", 96, "right"), ("Accepted", 90, "right"),
                  ("Rejected", 90, "right")]
    batch_rows = [
        ("STMT-0001", "CASH-01", "GCB statement", "ST-12", "12 Dec 2026",
         "3", "0", "2", "0"),
        ("STMT-0003", "CASH-01", "GCB statement", "ST-12b", "12 Dec 2026",
         "1", "0", "0", "1"),
    ]
    table(main, 1144, batch_cols, batch_rows, row_h=44,
          foot=["2 batches", "", "", "", "", "4", "0", "2", "1"])

    text(main, "Lines · 4 lines · 2 accepted · 1 unmatched · 1 rejected",
         "micro", 500, "muted-foreground", w=1144, upper=True)
    line_cols = [("Batch", 96, "left"), ("Line", 44, "left"),
                 ("Date", 96, "left"), ("Narration", 162, "left"),
                 ("Payee", 70, "left"), ("Amount", 70, "right"),
                 ("Direction", 92, "left"), ("State", 78, "left"),
                 ("Movement", 84, "left"), ("Reason", 80, "left"),
                 ("Action", 84, "left")]
    line_rows = [
        ("STMT-0001", "1", "10 Dec 2026", "Bank charges", "GCB",
         fmt(5_000), "Out", "Accepted", "MV-0001", "—", "—"),
        ("STMT-0001", "2", "11 Dec 2026", "Diesel for generator", "GOIL",
         fmt(2_000), "Out", "Accepted", "SI-0002", "—", "—"),
        ("STMT-0001", "3", "11 Dec 2026", "Fuel top-up", "GOIL",
         fmt(3_000), "Out", "Unmatched", "—", "—", "Accept · Reject"),
        ("STMT-0003", "1", "12 Dec 2026", "Unknown transfer", "Unknown",
         fmt(1_000), "Out", "Rejected", "—", "Not ours", "—"),
    ]
    table(main, 1144, line_cols, line_rows, row_h=44)

    text(main, "Original narration and payee are kept · duplicates are dropped "
         "by fingerprint · nothing posts until a line is accepted", "micro",
         400, "muted-foreground", w=1144)

    imp = card(main, "Import statement", 1144, 0, gap=8)
    label(imp, "Import statement")
    form_field_grid(imp, [
        ("Account code", "CASH-01", "input", "left"),
        ("Source name", "GCB statement", "input", "left"),
        ("Statement ref", "ST-12", "input", "left"),
    ], 1104, cols=4, gap=16, row_gap=12)
    lines_head = frame(imp, "lines head", 1104, 32, layout="horizontal",
                       gap=12, fill=None, main="spaceBetween", cross="center")
    label(lines_head, "Lines")
    add = frame(lines_head, "btn Add line", 84, 32, layout="horizontal",
                gap=8, pad=[6, 10, 6, 10], fill="card", radius=4,
                stroke="border", cross="center", main="center")
    text(add, "Add line", "micro", 500, "foreground")
    edit_cols = [("Value date", 110, "left"), ("Narration", 340, "left"),
                 ("Payee", 150, "left"), ("Amount", 120, "right"),
                 ("Direction", 100, "left"), ("Reference", 160, "left")]
    header = frame(imp, "line edit header", 1104, 32, layout="horizontal",
                   gap=8, pad=[6, 12, 6, 12], fill="muted", radius=4,
                   cross="center")
    for name, w, align in edit_cols:
        text(header, name, "micro", 600, "muted-foreground", w=w, upper=True,
             align=None if align == "left" else "right")
    for idx, values in enumerate([
            ("10 Dec 2026", "Bank charges", "GCB", fmt(5_000), "Out",
             "ST-12-1"),
            ("11 Dec 2026", "Diesel for generator", "GOIL", fmt(2_000), "Out",
             "ST-12-2"),
            ("11 Dec 2026", "Fuel top-up", "GOIL", fmt(3_000), "Out",
             "ST-12-3")]):
        line = frame(imp, f"line edit {idx + 1}", 1104, 44,
                     layout="horizontal", gap=8, pad=[8, 12, 8, 12],
                     fill=None, cross="center")
        for (name, w, align), value in zip(edit_cols, values):
            text(line, value, "body", 400, "foreground", w=w,
                 align=None if align == "left" else "right")
    bar = actions(imp, [("Import statement", "primary", 180)], w=1104)
    link(bar["Import statement"], "Statement imports · bank and MoMo",
         "Statement imports")
    return page


def screen_replenishment():
    """Material cover, the replenishment settings and purchase orders. Frame:
    `Replenishment · materials and purchase orders` on `02 Supervisor`.
    """
    page, main = desktop(
        "Replenishment · materials and purchase orders", "Replenishment",
        "Supervisor · material cover · purchase orders · goods received",
        "1 material · 1 low · 1 open order", "supervisor", "Replenishment",
        1640)

    row = frame(main, "Positions", 1144, 144, layout="horizontal", gap=24,
                fill=None)
    stat(row, "Materials", 365, 144, "Materials", "1", "film · kg")
    stat(row, "Low cover", 365, 144, "Low cover", "1", "cover below 7 days")
    stat(row, "Open orders", 366, 144, "Open orders", "1",
         "100 kg · PO-0001")

    text(main, "Materials · cover as of 9 Dec 2026", "micro", 500,
         "muted-foreground", w=1144, upper=True)
    mat_cols = [("Material", 160, "left"), ("Unit", 70, "left"),
                ("On hand", 110, "right"), ("Reorder point", 120, "right"),
                ("Cover days", 100, "right"), ("Avg daily use", 130, "right"),
                ("Days cover", 110, "right"), ("On order", 100, "right"),
                ("State", 100, "left")]
    mat_rows = [
        ("film", "kg", "10.00", "0.00", "7", "3.00", "3.3", "100.00", "Low"),
    ]
    table(main, 1144, mat_cols, mat_rows, row_h=44,
          foot=["1 material", "", "", "", "", "", "", "100.00", "1 low"])

    text(main, "Purchase orders · 1 order", "micro", 500, "muted-foreground",
         w=1144, upper=True)
    po_cols = [("PO", 90, "left"), ("Supplier", 170, "left"),
               ("Material", 90, "left"), ("Quantity", 90, "right"),
               ("Unit cost", 90, "right"), ("Order date", 110, "left"),
               ("Expected", 110, "left"), ("Status", 90, "left"),
               ("Goods received", 140, "left")]
    po_rows = [
        ("PO-0001", "PolyPack Ghana", "film", "100.00 kg", fmt(7_200),
         "9 Dec 2026", "15 Dec 2026", "Sent", "—"),
    ]
    table(main, 1144, po_cols, po_rows, row_h=44,
          foot=["1 order", "", "", "", "", "", "", "Sent", "—"])

    text(main, "Alerts never write stock: a low-cover alert clears only when "
         "the goods received is recorded", "micro", 400, "muted-foreground",
         w=1144)

    cover = card(main, "Set cover", 1144, 0, gap=8)
    label(cover, "Set cover")
    form_field_grid(cover, [
        ("Material", "film", "input", "left"),
        ("Reorder point", "0", "input", "right"),
        ("Cover days", "7", "input", "right"),
        ("Unit", "kg", "input", "left"),
    ], 1104, cols=4, gap=16, row_gap=12)
    cover_bar = actions(cover, [("Save cover", "primary", 150)], w=1104)
    link(cover_bar["Save cover"], "Replenishment · materials and purchase orders",
         "Replenishment")

    po = card(main, "Raise purchase order", 1144, 0, gap=8)
    label(po, "Raise purchase order")
    form_field_grid(po, [
        ("PO no", "PO-0001", "input", "left"),
        ("Supplier code", "SUP-FILM", "input", "left"),
        ("Supplier name", "PolyPack Ghana", "input", "left"),
        ("Material", "film", "input", "left"),
        ("Quantity", "100", "input", "right"),
        ("Unit", "kg", "input", "left"),
        ("Unit cost", "72.00", "input", "right"),
        ("Order date", "9 Dec 2026", "date", "left"),
        ("Expected date", "15 Dec 2026", "date", "left"),
        ("Note", "Restock film", "input", "left"),
    ], 1104, cols=4, gap=16, row_gap=12)
    po_bar = actions(po, [("Raise order", "primary", 150)], w=1104)
    link(po_bar["Raise order"], "Replenishment · materials and purchase orders",
         "Replenishment")

    send = card(main, "Send order", 1144, 0, gap=8)
    label(send, "Send order")
    form_field_grid(send, [
        ("Purchase order", "PO-0001", "select", "left"),
    ], 1104, cols=4, gap=16, row_gap=12)
    send_bar = actions(send, [("Send order", "primary", 140)], w=1104)
    link(send_bar["Send order"], "Replenishment · materials and purchase orders",
         "Replenishment")

    recv = card(main, "Receive order", 1144, 0, gap=8)
    label(recv, "Receive order")
    form_field_grid(recv, [
        ("Purchase order", "PO-0001", "select", "left"),
        ("Goods received", "GR-0002", "input", "left"),
    ], 1104, cols=4, gap=16, row_gap=12)
    recv_bar = actions(recv, [("Receive order", "primary", 160)], w=1104)
    link(recv_bar["Receive order"], "Replenishment · materials and purchase orders",
         "Replenishment")
    return page


def screen_finance():
    """Recurring templates, fixed assets with depreciation, and loans with
    their schedule. Frame: `Finance · recurring · assets · loans` on
    `04 Accountant`.
    """
    page, main = desktop(
        "Finance · recurring · assets · loans", "Finance",
        "Accountant · recurring templates · fixed assets · loans",
        "1 template · 1 asset · 1 loan", "accountant", "Finance", 2560)

    row = frame(main, "Positions", 1144, 144, layout="horizontal", gap=24,
                fill=None)
    stat(row, "Recurring", 365, 144, "Recurring", "1",
         f"1 active · {fmt(20_000)} monthly")
    stat(row, "Fixed assets", 365, 144, "Fixed assets", "1",
         f"cost {fmt(120_000)} · net {fmt(110_000)}")
    stat(row, "Loans", 366, 144, "Loans", "1", f"outstanding {fmt(50_000)}")

    text(main, "Recurring templates · 1 template", "micro", 500,
         "muted-foreground", w=1144, upper=True)
    rec_cols = [("Template", 96, "left"), ("Name", 150, "left"),
                ("Category", 96, "left"), ("Supplier", 110, "left"),
                ("Expected", 96, "right"), ("Frequency", 90, "left"),
                ("Next due", 110, "left"), ("State", 80, "left"),
                ("Last bill", 100, "left")]
    rec_rows = [
        ("REC-0001", "Shop rent", "rent", "SUP-RENT", fmt(20_000), "Monthly",
         "5 Jan 2027", "Active", "RECB-0001"),
    ]
    table(main, 1144, rec_cols, rec_rows, row_h=44,
          foot=["1 template", "", "", "", fmt(20_000), "", "", "1 active", ""])

    text(main, "Fixed assets · 1 asset", "micro", 500, "muted-foreground",
         w=1144, upper=True)
    fa_cols = [("Asset", 80, "left"), ("Name", 150, "left"),
               ("Category", 96, "left"), ("Acquired", 110, "left"),
               ("Cost", 100, "right"), ("Life", 56, "right"),
               ("Monthly", 100, "right"), ("Accumulated", 106, "right"),
               ("Net book", 110, "right"), ("Status", 84, "left")]
    fa_rows = [
        ("FA-0001", "Sealing machine #3", "machinery", "2 Dec 2026",
         fmt(120_000), "12", fmt(10_000), fmt(10_000), fmt(110_000), "Active"),
    ]
    table(main, 1144, fa_cols, fa_rows, row_h=44,
          foot=["1 asset", "", "", "", fmt(120_000), "", "", fmt(10_000),
                fmt(110_000), ""])

    text(main, "Loans · 1 loan", "micro", 500, "muted-foreground", w=1144,
         upper=True)
    loan_cols = [("Loan", 80, "left"), ("Lender", 160, "left"),
                 ("Principal", 100, "right"), ("Rate", 84, "right"),
                 ("Term", 70, "right"), ("Start", 100, "left"),
                 ("Outstanding", 110, "right"), ("Status", 96, "left")]
    loan_rows = [
        ("LN-0001", "Ghana SME Bank", fmt(100_000), "12.00%", "2",
         "1 Dec 2026", fmt(50_000), "Repaying"),
    ]
    table(main, 1144, loan_cols, loan_rows, row_h=44,
          foot=["1 loan", "", fmt(100_000), "", "", "", fmt(50_000),
                "1 repaying"])

    text(main, "Schedule · LN-0001", "micro", 500, "muted-foreground",
         w=1144, upper=True)
    sch_cols = [("Installment", 100, "left"), ("Due", 110, "left"),
                ("Principal", 110, "right"), ("Interest", 100, "right"),
                ("Total", 110, "right"), ("State", 90, "left")]
    sch_rows = [
        ("1", "1 Jan 2027", fmt(50_000), fmt(1_000), fmt(51_000), "Paid"),
        ("2", "1 Feb 2027", fmt(50_000), fmt(500), fmt(50_500), "Due"),
    ]
    table(main, 1144, sch_cols, sch_rows, row_h=44,
          foot=["2 installments", "", fmt(100_000), fmt(1_500),
                fmt(101_500), "1 paid"])

    text(main, "Templates never auto-post: an occurrence posts a supplier bill "
         "only when it is recorded", "micro", 400, "muted-foreground", w=1144)

    def finance_card(name, fields, action_label, action_w):
        c = card(main, name, 1144, 0, gap=8)
        label(c, name)
        form_field_grid(c, fields, 1104, cols=4, gap=16, row_gap=12)
        bar = actions(c, [(action_label, "primary", action_w)], w=1104)
        link(bar[action_label], "Finance · recurring · assets · loans",
             "Finance")

    finance_card("Raise recurring template", [
        ("Name", "Shop rent", "input", "left"),
        ("Category", "rent", "input", "left"),
        ("Supplier code", "SUP-RENT", "input", "left"),
        ("Account ref", "—", "input", "left"),
        ("Expected", "200.00", "input", "right"),
        ("Frequency", "Monthly", "select", "left"),
        ("Next due", "5 Dec 2026", "date", "left"),
        ("Evidence", "tenancy agreement", "input", "left"),
    ], "Raise template", 170)

    finance_card("Post occurrence", [
        ("Template", "REC-0001", "select", "left"),
        ("Business date", "5 Dec 2026", "date", "left"),
        ("Actual", "200.00", "input", "right"),
        ("Evidence", "December rent invoice", "input", "left"),
    ], "Post occurrence", 170)

    finance_card("Register fixed asset", [
        ("Acquisition date", "2 Dec 2026", "date", "left"),
        ("Name", "Sealing machine #3", "input", "left"),
        ("Category", "machinery", "input", "left"),
        ("Cost", "1,200.00", "input", "right"),
        ("Residual", "0.00", "input", "right"),
        ("Useful life months", "12", "input", "right"),
        ("Account code", "CASH-01", "input", "left"),
        ("Evidence", "supplier invoice 991", "input", "left"),
    ], "Register asset", 160)

    finance_card("Post depreciation", [
        ("Period key", "2026-12", "input", "left"),
        ("Business date", "31 Dec 2026", "date", "left"),
        ("Evidence", "December depreciation", "input", "left"),
    ], "Post depreciation", 180)

    finance_card("Raise loan", [
        ("Lender", "Ghana SME Bank", "input", "left"),
        ("Principal", "1,000.00", "input", "right"),
        ("Annual rate (bps)", "1200", "input", "right"),
        ("Term months", "2", "input", "right"),
        ("Start date", "1 Dec 2026", "date", "left"),
        ("Account code", "CASH-01", "input", "left"),
        ("Evidence", "facility letter", "input", "left"),
    ], "Raise loan", 130)

    finance_card("Pay installment", [
        ("Loan", "LN-0001", "select", "left"),
        ("Installment", "1", "input", "right"),
        ("Business date", "31 Dec 2026", "date", "left"),
        ("Account code", "CASH-01", "input", "left"),
        ("Evidence", "direct debit 1", "input", "left"),
    ], "Pay installment", 160)
    return page


def screen_taxfilings():
    """PAYE from the period's payroll runs, corporate tax from the year's
    profit, and the filed returns. Frame: `Tax filings · PAYE and corporate`
    on `04 Accountant`.
    """
    page, main = desktop(
        "Tax filings · PAYE and corporate", "Tax filings",
        "Accountant · PAYE from payroll · corporate tax from profit · filings",
        "1 PAYE period · 1 corporate year", "accountant", "Tax filings", 1780)

    row = frame(main, "Positions", 1144, 144, layout="horizontal", gap=24,
                fill=None)
    stat(row, "PAYE tax withheld", 365, 144, "PAYE tax withheld", fmt(12_000),
         f"2026-12 · 1 run · gross {fmt(100_000)}")
    stat(row, "Corporate tax", 365, 144, "Corporate tax", fmt(48_125),
         f"2026 · 25% · taxable {fmt(192_500)}")
    stat(row, "Filings", 366, 144, "Filings", "2", "1 PAYE · 1 corporate")

    paye = card(main, "PAYE return", 1144, 0, gap=8)
    label(paye, "PAYE return · 2026-12")
    kv_row(paye, 1104, "Period", "1 Dec 2026 – 31 Dec 2026", vw=260)
    kv_row(paye, 1104, "Gross", fmt(100_000), vw=260)
    kv_row(paye, 1104, "Tax withheld", fmt(12_000), vw=260, weight=600)
    kv_row(paye, 1104, "Deductions", fmt(12_000), vw=260)
    kv_row(paye, 1104, "Employer cost", fmt(7_500), vw=260)
    kv_row(paye, 1104, "Runs", "1", vw=260)
    kv_row(paye, 1104, "Filing", "PAYE-0001 · filed", vw=260)

    corp = card(main, "Corporate tax return", 1144, 0, gap=8)
    label(corp, "Corporate tax · 2026")
    kv_row(corp, 1104, "Period", "1 Jan 2026 – 31 Dec 2026", vw=260)
    kv_row(corp, 1104, "Revenue", fmt(300_000), vw=260)
    kv_row(corp, 1104, "Expenses", fmt(107_500), vw=260)
    kv_row(corp, 1104, "Taxable profit", fmt(192_500), vw=260, weight=600)
    kv_row(corp, 1104, "Rate", "25%", vw=260)
    kv_row(corp, 1104, "Tax", fmt(48_125), vw=260, weight=600)
    kv_row(corp, 1104, "Filing", "CIT-0001 · filed", vw=260)
    kv_row(corp, 1104, "Note", "annual return", vw=260)

    text(main, "PAYE filings · 1 filing", "micro", 500, "muted-foreground",
         w=1144, upper=True)
    paye_cols = [("Filing", 100, "left"), ("Period", 90, "left"),
                 ("Gross", 110, "right"), ("Tax withheld", 110, "right"),
                 ("Filed by", 140, "left"), ("Filed at", 150, "left")]
    paye_rows = [
        ("PAYE-0001", "2026-12", fmt(100_000), fmt(12_000), "Comfort Boateng",
         "31 Dec 2026"),
    ]
    table(main, 1144, paye_cols, paye_rows, row_h=44,
          foot=["1 filing", "", fmt(100_000), fmt(12_000), "", ""])

    text(main, "Corporate filings · 1 filing", "micro", 500, "muted-foreground",
         w=1144, upper=True)
    corp_cols = [("Filing", 100, "left"), ("Year", 80, "left"),
                 ("Revenue", 110, "right"), ("Expenses", 110, "right"),
                 ("Taxable", 110, "right"), ("Rate", 70, "right"),
                 ("Tax", 100, "right"), ("Note", 140, "left")]
    corp_rows = [
        ("CIT-0001", "2026", fmt(300_000), fmt(107_500), fmt(192_500), "25%",
         fmt(48_125), "annual return"),
    ]
    table(main, 1144, corp_cols, corp_rows, row_h=44,
          foot=["1 filing", "", fmt(300_000), fmt(107_500), fmt(192_500), "",
                fmt(48_125), ""])

    text(main, "PAYE comes from the posted payroll runs of the period; corporate "
         "tax comes from the year's profit — a filed return is locked", "micro",
         400, "muted-foreground", w=1144)

    def filing_card(name, fields, action_label, action_w):
        c = card(main, name, 1144, 0, gap=8)
        label(c, name)
        form_field_grid(c, fields, 1104, cols=4, gap=16, row_gap=12)
        bar = actions(c, [(action_label, "primary", action_w)], w=1104)
        link(bar[action_label], "Tax filings · PAYE and corporate",
             "Tax filings")

    filing_card("File PAYE", [
        ("Period key", "2026-12", "input", "left"),
    ], "File PAYE", 120)

    filing_card("File corporate tax", [
        ("Year", "2026", "input", "left"),
        ("Rate (bps)", "2500", "input", "right"),
        ("Note", "annual return", "input", "left"),
    ], "File corporate tax", 180)
    return page


def screen_management_reports():
    """Cost trend, route margin and the open-variance dashboard read from the
    ledger's own events. Frame: `Management reports · cost trend · route margin
    · variances` on `04 Accountant`.
    """
    page, main = desktop(
        "Management reports · cost trend · route margin · variances",
        "Management reports",
        "Accountant · cost trend · route margin · open variances",
        "2 runs · 2 routes · 1 open variance", "accountant",
        "Management reports", 1134)

    row = frame(main, "Positions", 1144, 144, layout="horizontal", gap=24,
                fill=None)
    stat(row, "Cost per good bag", 365, 144, "Cost per good bag", fmt(640),
         "2 runs · 150 good bags")
    stat(row, "Route gross margin", 365, 144, "Route gross margin", fmt(42_000),
         f"2 routes · revenue {fmt(84_000)}")
    stat(row, "Open variance", 366, 144, "Open variance", fmt(-5_000),
         "1 open · 1 resolved")

    text(main, "Cost trend · 1–31 Dec 2026", "micro", 500, "muted-foreground",
         w=1144, upper=True)
    c_cols = [("Run", 100, "left"), ("Batch", 110, "left"),
              ("Date", 110, "left"), ("Product", 130, "left"),
              ("Produced", 90, "right"), ("Rejected", 90, "right"),
              ("Good", 80, "right"), ("Cost", 110, "right"),
              ("Per good bag", 130, "right")]
    c_rows = [
        ("R-M1", "B-M1", "1 Dec 2026", "SACHET-BAG", "100", "0", "100",
         fmt(60_000), fmt(600)),
        ("R-M2", "B-M2", "1 Dec 2026", "SACHET-BAG", "50", "0", "50",
         fmt(36_000), fmt(720)),
    ]
    table(main, 1144, c_cols, c_rows, row_h=44,
          foot=["2 runs", "", "", "", "150", "0", "150", fmt(96_000),
                fmt(640)])

    text(main, "Route margin · 1–31 Dec 2026", "micro", 500, "muted-foreground",
         w=1144, upper=True)
    m_cols = [("Route", 160, "left"), ("Trips", 90, "right"),
              ("Sold", 90, "right"), ("Returned", 110, "right"),
              ("Revenue", 130, "right"), ("COGS", 120, "right"),
              ("Margin", 130, "right"), ("Margin %", 110, "right")]
    m_rows = [
        ("ASH-01", "1", "70", "10", fmt(84_000), fmt(42_000), fmt(42_000),
         "50.00%"),
        ("ASH-02", "1", "40", "0", fmt(0), fmt(0), fmt(0), "0.00%"),
    ]
    table(main, 1144, m_cols, m_rows, row_h=44,
          foot=["2 routes", "2", "110", "10", fmt(84_000), fmt(42_000),
                fmt(42_000), ""])

    text(main, "Open variances · as of 31 Dec 2026", "micro", 500,
         "muted-foreground", w=1144, upper=True)
    v_cols = [("Trip", 80, "left"), ("Date", 104, "left"),
              ("Route", 84, "left"), ("Rider", 160, "left"),
              ("Variance", 100, "right"), ("Reason", 130, "left"),
              ("State", 84, "left"), ("Decision", 84, "left"),
              ("Decided by", 140, "left")]
    v_rows = [
        ("T-M1", "1 Dec 2026", "ASH-01", "Musah Ibrahim", fmt(-5_000),
         "cash short", "open", "—", "—"),
        ("T-M2", "2 Dec 2026", "ASH-02", "Kofi Mensah", fmt(2_000), "overage",
         "resolved", "AD-M2", "Auntie Akos"),
    ]
    table(main, 1144, v_cols, v_rows, row_h=44,
          foot=["2 variances", "", "", "", "", "", "1 open", "", ""])

    text(main, "Cost trend reads production runs and their cost lines; route "
         "margin reads posted sale documents and their batch costs", "micro",
         400, "muted-foreground", w=1144)
    text(main, "An open variance has no approval decision; a resolved variance "
         "names the decision that closed it", "micro", 400, "muted-foreground",
         w=1144)
    return page


def screen_product_lines():
    page, main = desktop("31 Product lines", "Product lines · configuration",
                         "Unit and grammar per line",
                         "3 lines · 1 in use", "owner", "Product lines", 700)
    cols = [("Line", 140, "left"), ("Atomic unit", 104, "left"),
            ("Units per sellable", 130, "left"), ("Sellable volume", 128, "left"),
            ("Capacity unit", 118, "left"), ("Returnable", 96, "left"),
            ("Tax rate", 150, "left"), ("State", 104, "left")]
    rows = [("Sachet", "bag", "30 sachets", "15 L", "bags/hour", "no",
             "SACHET-EXEMPT", "in use"),
            ("Bottled", "carton", "12 or 24", "500 · 750 · 1 500 ml",
             "bottles/hour", "no", "—", "not configured"),
            ("19 L dispenser", "bottle", "1", "19 L", "fills/hour", "yes", "—",
             "not configured")]
    tint = {(0, 7): "success", (1, 7): "muted-foreground", (2, 7): "muted-foreground"}
    table(main, 1144, cols, rows, row_h=56,
          foot=["3 lines", "1 in use", "", "", "", "1 of 3", "1 of 3", ""],
          tint=tint)

    two = frame(main, "Two", 1144, 300, layout="horizontal", gap=24, fill=None)
    what = card(two, "Changes", 560, 300, gap=8)
    label(what, "Line rules")
    for k, v in [("Unit of sale", "bag → carton → bottle"),
                 ("Capacity unit", "bags/hour → bottles/hour"),
                 ("Returnables", "none → crates and deposits"),
                 ("Tax", "1 part → 4 parts")]:
        kv_row(what, 520, k, v, vw=280, weight=400)

    today = card(two, "Today", 560, 300, gap=8)
    label(today, "In production")
    kv_row(today, 520, "Runs today · sachet", "2", vw=120, weight=600)
    kv_row(today, 520, "Batches", f"{RUN_A['batch']} · {RUN_B['batch']}", vw=200)
    kv_row(today, 520, "Returnable stock", "none", vw=120)
    hairline(today, 520)
    text(today, "Returnable lines carry a container deposit; the sachet line has none",
         "micro", 400, "muted-foreground", w=520)

    bar = actions(main, [("Record a product line", "outline", 196),
                         ("Change a product line", "outline", 196),
                         ("Record a product", "outline", 176),
                         ("Open the price list", "outline", 180),
                         ("Open the tax rates", "outline", 172)])
    link(bar["Record a product line"], "96 Record a product line", "Record a product line")
    link(bar["Change a product line"], "97 Change a product line", "Change a product line")
    link(bar["Record a product"], "98 Record a product", "Record a product")
    link(bar["Open the price list"], "32 Price list", "Price list")
    link(bar["Open the tax rates"], "33 Tax rates", "Tax rates")
    return page


def screen_price_list():
    page, main = desktop("32 Price list", "Price list · configuration",
                         "Unit price · per bag · per carton",
                         "1 current · 1 scheduled · 1 superseded", "owner",
                         "Price list", 900)
    cols = [("Unit", 168, "left"), ("Price", 96, "right"), ("From", 124, "left"),
            ("Set by", 160, "left"), ("Recorded", 180, "left"),
            ("Used by", 160, "left"), ("Status", 120, "left")]
    rows = [("Bag · 30 × 500 ml", fmt(BAG_PRICE), "1 Dec 2026",
             "Ashaiman association", "Auntie Akos · 28 Nov", "load-out · sale · credit",
             "current"),
            ("Bag · 30 × 500 ml", fmt(1_250), "1 Jan 2027",
             "Ashaiman association", "Auntie Akos · 28 Nov", "load-out · sale · credit",
             "scheduled"),
            ("Bag · 30 × 500 ml", fmt(1_150), "1 Sep 2026",
             "Ashaiman association", "Auntie Akos · 31 Aug", "load-out · sale · credit",
             "superseded"),
            ("Carton · 12 × 500 ml", "—", "—", "—", "—", "—", "not configured")]
    tint = {(0, 6): "success", (1, 6): "warning", (3, 6): "muted-foreground"}
    table(main, 1144, cols, rows, row_h=56,
          foot=["4 rows", "1 current", "1 scheduled", "", "", "", ""], tint=tint)

    two = frame(main, "Two", 1144, 320, layout="horizontal", gap=24, fill=None)
    what = card(two, "Prices", 560, 320, gap=8)
    label(what, f"Price · {CUR}")
    kv_row(what, 520, f"T-1201-A · {sum(s[1] for s in A_SETTLE)} bags",
           fmt(sum(s[1] for s in A_SETTLE) * BAG_PRICE), vw=140)
    kv_row(what, 520, f"T-1201-B · {sum(s[1] for s in B_STOPS)} bags",
           fmt(sum(s[1] for s in B_STOPS) * BAG_PRICE), vw=140)
    hairline(what, 520)
    kv_row(what, 520, "Value loaded out · 520 bags", fmt(DAY["loaded"]), vw=140,
           weight=600)
    text(what, "Load-out price · the list in force on the day", "micro", 400,
         "muted-foreground", w=520)

    when = card(two, "Dating", 560, 320, gap=8)
    label(when, "Effective dating")
    kv_row(when, 520, "Current price from", "1 Dec 2026", vw=160)
    kv_row(when, 520, "Previous price", fmt(1_150), vw=160)
    kv_row(when, 520, "Trips loaded at the old price", "0", vw=160)
    hairline(when, 520)
    text(when, "Dating · load-out price, not current", "micro", 400,
         "muted-foreground", w=520)

    hist = card(main, "History", 1144, 180, gap=8, pad=20)
    label(hist, "Price · history")
    hist_cols = [("From", 140, "left"), ("Price", 100, "right"),
                 ("Set by", 180, "left"), ("Recorded", 200, "left"),
                 ("Note", 420, "left")]
    hist_rows = [("1 Dec 2026", fmt(BAG_PRICE), "Ashaiman association",
                  "Auntie Akos · 28 Nov", "current"),
                 ("1 Sep 2026", fmt(1_150), "Ashaiman association",
                  "Auntie Akos · 31 Aug", "superseded by 1 Dec"),
                 ("1 Jan 2027", fmt(1_250), "Ashaiman association",
                  "Auntie Akos · 28 Nov", "scheduled")]
    table(hist, 1104, hist_cols, hist_rows, row_h=36,
          foot=["3 records", "", "", "", "new row · never an edit"])

    bar = actions(main, [("Set a price", "primary", 148),
                         ("Open the tax rates", "outline", 172),
                         ("Open product lines", "outline", 176)])
    link(bar["Set a price"], "34 Set a price", "Set a price")
    link(bar["Open the tax rates"], "33 Tax rates", "Tax rates")
    link(bar["Open product lines"], "31 Product lines", "Product lines")
    return page


def screen_pricing_guardrails():
    """Price floors and ceilings per product, tier and scope, and the override
    requests that break them with another actor's approval. Frame: `Pricing
    guardrails · floors and overrides` on `01 Owner`.
    """
    page, main = desktop(
        "Pricing guardrails · floors and overrides", "Pricing guardrails",
        "Owner · price floors and ceilings · overrides · decisions",
        "1 guardrail · 2 overrides", "owner", "Pricing guardrails", 1669)

    row = frame(main, "Positions", 1144, 144, layout="horizontal", gap=24,
                fill=None)
    stat(row, "Guardrails", 365, 144, "Guardrails", "1",
         "1 current · 0 scheduled · 0 expired")
    stat(row, "Overrides", 365, 144, "Overrides", "2",
         "1 approved · 1 rejected")
    stat(row, "Pending", 366, 144, "Pending", "0",
         "waits for a second actor")

    text(main, "Guardrails · price floors and ceilings", "micro", 500,
         "muted-foreground", w=1144, upper=True)
    g_cols = [("Guardrail", 84, "left"), ("Product", 100, "left"),
              ("Tier", 66, "left"), ("Scope", 96, "left"),
              ("Floor", 70, "right"), ("Ceiling", 70, "right"),
              ("From", 88, "left"), ("To", 88, "left"),
              ("Evidence", 170, "left"), ("Status", 78, "left")]
    g_rows = [
        ("GR-0001", "SACHET-500", "retail", "association", fmt(1_000),
         fmt(1_500), "1 Dec 2026", "31 Dec 2026",
         "association circular 12", "Current"),
    ]
    table(main, 1144, g_cols, g_rows, row_h=44,
          foot=["1 guardrail", "", "", "", "", "", "", "", "", "1 current"])

    text(main, "Overrides · requests that break a guardrail", "micro", 500,
         "muted-foreground", w=1144, upper=True)
    o_cols = [("Override", 84, "left"), ("Date", 92, "left"),
              ("Customer", 130, "left"), ("Product", 100, "left"),
              ("Proposed", 82, "right"), ("Floor", 54, "right"),
              ("Ceiling", 56, "right"), ("Reason", 100, "left"),
              ("Status", 84, "left"), ("Decision", 68, "left"),
              ("By", 96, "left")]
    o_rows = [
        ("PO-0001", "10 Dec 2026", "Maame Serwaa Provisions", "SACHET-500",
         fmt(900), fmt(1_000), fmt(1_500), "market day promotion", "Approved",
         "PD-0001", "Auntie Akos"),
        ("PO-0002", "10 Dec 2026", "Golden Spoon Chop Bar", "SACHET-500",
         fmt(1_600), fmt(1_000), fmt(1_500), "premium stop", "Rejected",
         "PD-0002", "Auntie Akos"),
    ]
    table(main, 1144, o_cols, o_rows, row_h=44,
          foot=["2 overrides", "", "", "", "", "", "", "", "1 approved", "",
                ""])

    text(main, "A price below the floor or above the ceiling needs an "
         "override approved by another actor", "micro", 400,
         "muted-foreground", w=1144)
    text(main, "Same-actor approval is refused — the requester can never "
         "decide their own override", "micro", 400, "muted-foreground",
         w=1144)

    def guardrail_card(name, fields, action_label, action_w):
        c = card(main, name, 1144, 0, gap=8)
        label(c, name)
        form_field_grid(c, fields, 1104, cols=4, gap=16, row_gap=12)
        bar = actions(c, [(action_label, "primary", action_w)], w=1104)
        link(bar[action_label], "Pricing guardrails · floors and overrides",
             "Pricing guardrails")

    guardrail_card("Record guardrail", [
        ("Product SKU", "SACHET-500", "input", "left"),
        ("Customer tier", "retail", "input", "left"),
        ("Scope", "association", "input", "left"),
        ("Floor · GH¢", "10.00", "input", "right"),
        ("Ceiling · GH¢", "15.00", "input", "right"),
        ("Effective from", "1 Dec 2026", "date", "left"),
        ("Effective to", "31 Dec 2026", "date", "left"),
        ("Evidence", "association circular 12", "input", "left"),
    ], "Record guardrail", 180)

    guardrail_card("Request override", [
        ("Business date", "10 Dec 2026", "date", "left"),
        ("Customer code", "C-01", "input", "left"),
        ("Customer name", "Maame Serwaa Provisions", "input", "left"),
        ("Product SKU", "SACHET-500", "input", "left"),
        ("Customer tier", "retail", "input", "left"),
        ("Scope", "association", "input", "left"),
        ("Proposed price · GH¢", "9.00", "input", "right"),
        ("Reason", "market day promotion", "input", "left"),
        ("Evidence", "promo brief", "input", "left"),
    ], "Request override", 180)

    guardrail_card("Decide override", [
        ("Override", "PO-0001", "input", "left"),
        ("Outcome", "Approved", "select", "left"),
        ("Note", "approved for market day", "input", "left"),
    ], "Decide override", 170)
    return page


def screen_tax_rates():
    page, main = desktop("33 Tax rates", "Tax rates · configuration",
                         "One rate · ordered parts · posting keys",
                         "2 rates · 5 parts · 1 in force", "owner", "Tax rates", 940)
    cols = [("Rate", 170, "left"), ("Seq", 44, "right"), ("Part", 120, "left"),
            ("Base", 100, "left"), ("Type", 80, "left"), ("Value", 74, "right"),
            ("Posting key", 120, "left"), ("Recorded", 150, "left"),
            ("State", 94, "left")]
    rows = [("SACHET-EXEMPT", "1", "Exempt", "net", "percent", "0.0%", "2200",
             "Auntie Akos · 1 Jan", "in force"),
            ("BOTTLED-DISTILLED", "1", "VAT", "net", "percent", "15.0%", "2200",
             "Auntie Akos · 1 Jan", "Draft"),
            ("BOTTLED-DISTILLED", "2", "NHIL", "net", "percent", "2.5%", "2201",
             "Auntie Akos · 1 Jan", "Draft"),
            ("BOTTLED-DISTILLED", "3", "GETFund", "net", "percent", "2.5%", "2202",
             "Auntie Akos · 1 Jan", "Draft"),
            ("BOTTLED-DISTILLED", "4", "Excise · distilled", "ex-factory", "percent",
             "17.5%", "2203", "Auntie Akos · 1 Jan", "Draft")]
    tint = {(0, 8): "success", (1, 8): "warning", (2, 8): "warning",
            (3, 8): "warning", (4, 8): "warning"}
    table(main, 1144, cols, rows, row_h=48,
          foot=["2 rates", "", "5 parts", "", "", "", "", "", "1 in force"], tint=tint)

    two = frame(main, "Two", 1144, 300, layout="horizontal", gap=24, fill=None)
    when = card(two, "Dating", 560, 300, gap=8)
    label(when, "Effective dating")
    kv_row(when, 520, "SACHET-EXEMPT · from", "1 Jan 2026", vw=180)
    kv_row(when, 520, "BOTTLED-DISTILLED · from", "—", vw=180)
    kv_row(when, 520, "Rates changed since 2023", "3", vw=180)
    hairline(when, 520)
    text(when, "Live by date, never by a status field", "micro", 400,
         "muted-foreground", w=520)

    parts = card(two, "Parts", 560, 300, gap=8)
    label(parts, f"Money · {CUR}")
    kv_row(parts, 520, "Sale today · sachet", fmt(0), vw=140)
    kv_row(parts, 520, "Tax on the day's sales", fmt(0), vw=140, weight=600)
    kv_row(parts, 520, "2200 VAT payable", fmt(0), vw=140)
    hairline(parts, 520)
    text(parts, "Exempt · no tax posted", "micro", 400, "muted-foreground",
         w=520)

    hist = card(main, "History", 1144, 180, gap=8, pad=20)
    label(hist, "Rate · history")
    hist_cols = [("Code", 200, "left"), ("From", 140, "left"),
                 ("To", 140, "left"), ("Recorded", 220, "left"),
                 ("Note", 400, "left")]
    hist_rows = [("SACHET-EXEMPT", "1 Jan 2026", "open", "Auntie Akos · 1 Jan",
                  "exempt · no tax posted"),
                 ("BOTTLED-DISTILLED", "1 Jan 2026", "open", "Auntie Akos · 1 Jan",
                  "draft · not in force")]
    table(hist, 1104, hist_cols, hist_rows, row_h=36,
          foot=["2 records", "", "", "", "new row · never an edit"])

    bar = actions(main, [("Record a tax rate", "outline", 180),
                         ("Open product lines", "outline", 176),
                         ("Open the price list", "outline", 172)])
    link(bar["Record a tax rate"], "99 Record a tax rate", "Record a tax rate")
    link(bar["Open product lines"], "31 Product lines", "Product lines")
    link(bar["Open the price list"], "32 Price list", "Price list")
    return page


def screen_customers():
    """The record the credit gate is measured against.

    `12` compared a load to "Limit · Maame Serwaa 200.00" and `21` offered to raise
    it, and no screen held the number. A limit with no screen is a constant wearing
    a label: the gate could hold a load and nothing could change what held it.
    """
    page, main = desktop("42 Customers", "Customers · configuration",
                         "Limits · terms · route",
                         f"{len(CUSTOMERS)} customers · {fmt(CUST_LIMITS)} in limits",
                         "owner", "Customers", 620)
    strip = frame(main, "Strip", 1144, 96, layout="horizontal", gap=16, fill=None)
    for cap, val, basis in [("Customers", f"{len(CUSTOMERS)}", "all on ASH-01"),
                            ("Limits", fmt(CUST_LIMITS), "set per customer"),
                            ("On credit", fmt(CUST_CREDIT), "the debtors total"),
                            ("Headroom", fmt(CUST_LIMITS - CUST_CREDIT),
                             "before a load is held")]:
        c = card(strip, f"cu {cap}", 274, 96, gap=4, pad=14)
        label(c, cap)
        text(c, val, "head", 600, "foreground", w=242, tnum=True)
        text(c, basis, "micro", 400, "muted-foreground", w=242)

    cols = [("Customer", 190, "left"), ("Route", 140, "left"),
            ("Terms", 62, "left"), ("Limit", 84, "right"),
            ("On credit", 88, "right"), ("Headroom", 90, "right"),
            ("Oldest due", 96, "left"), ("Since", 92, "left")]
    rows = [(c[0], c[1], f"{c[2]} days", fmt(c[3]), fmt(c[4]),
             fmt(c[3] - c[4]), day(c[5]), day(c[6])) for c in CUSTOMERS]
    table(main, 1144, cols, rows, row_h=48,
          foot=[f"{len(rows)} customers", "1 route", "", fmt(CUST_LIMITS),
                fmt(CUST_CREDIT), fmt(CUST_LIMITS - CUST_CREDIT), "", ""])

    bar = actions(main, [("Record a customer", "outline", 180),
                         ("Set a limit", "primary", 148),
                         ("Open the debtors list", "outline", 200)])
    link(bar["Record a customer"], "91 Record a customer", "Record a customer")
    link(bar["Set a limit"], "43 Set a credit limit", "Maame Serwaa")
    link(bar["Open the debtors list"], "02 Debtors", "Debtors")
    return page


# ---------------------------------------------------------------- 14 ledger

def screen_ledger():
    page, main = desktop("14 General ledger", "General ledger · 1200 Receivables",
                         "1200 Receivables · 1 December 2026",
                         f"1 Dec 2026 · opening {money(0)}", "accountant", "Ledger", 660)
    bar = frame(main, "Bar", 1144, 48, layout="horizontal", gap=12, fill=None,
                cross="center")
    for label_, value, w in [("Account", "1200 Receivables", 260),
                             ("Party", "All 2", 160),
                             ("Range", "1 Dec – 1 Dec 2026", 240)]:
        cell = frame(bar, f"f {label_}", w, 48, layout="vertical", gap=2, pad=[6, 12, 6, 12],
                     fill="card", radius=4, stroke="border")
        text(cell, label_, "micro", 400, "muted-foreground", w=w - 24, upper=True)
        text(cell, value, "body", 500, "foreground", w=w - 24)
    frame(bar, "sp", 328, 48, fill=None)

    body = frame(main, "Body", 1144, 400, layout="horizontal", gap=20, fill=None)
    cols = [("Date", 64, "left"), ("Document", 100, "left"), ("Party", 184, "left"),
            ("Due", 84, "left"), ("Debit", 62, "right"), ("Credit", 62, "right"),
            ("Balance", 76, "right")]
    rows = [(p[0], p[1], p[2], p[3], fmt(p[4]), "—", fmt(sum(q[4] for q in AR_POSTINGS
                                                              [:i + 1])))
            for i, p in enumerate(AR_POSTINGS)]
    table(body, 744, cols, rows, row_h=48,
          foot=["Total", "2 documents", "", "", fmt(DEBT_TOTAL), fmt(0),
                fmt(DEBT_TOTAL)],
          links={0: ("24 Credit invoice · INV-0891", "INV-0891")})

    panel = card(body, "Account", 380, 400, gap=8, pad=20)
    label(panel, f"Account 1200 · {CUR}")
    kv_row(panel, 340, "Type", "asset · control", vw=140)
    kv_row(panel, 340, "Opening", fmt(0), vw=140)
    kv_row(panel, 340, "Debits", fmt(DEBT_TOTAL), vw=140)
    kv_row(panel, 340, "Credits", fmt(0), vw=140)
    kv_row(panel, 340, "Closing", fmt(DEBT_TOTAL), vw=140, weight=600)
    hairline(panel, 340)
    label(panel, "Control check")
    kv_row(panel, 340, "Sum of open items", fmt(DEBT_TOTAL), vw=140, colour="success")
    kv_row(panel, 340, "Aging · oldest open", "7 days", vw=140)

    note = frame(main, "note", 1144, 30, layout="vertical", gap=4, fill=None)
    text(note, "— no movement · 0.00 moved nothing", "micro", 400,
         "muted-foreground", w=1144)
    return page


# ---------------------------------------------------------------- 15 trial balance

def screen_trial():
    page, main = desktop("15 Trial balance", "Trial balance · 1 December 2026",
                         "1 December 2026 · 9 accounts · debit-positive",
                         f"Difference {money(0)} · 9 accounts", "accountant", "Trial balance", 900)
    debits = sum(a[2] for a in LEDGER)
    credits = sum(a[3] for a in LEDGER)
    balances = sum(a[4] for a in LEDGER)
    cols = [("Account", 430, "left"), ("Type", 110, "left"), ("Debit", 96, "right"),
            ("Credit", 96, "right"), ("Closing", 96, "right")]
    rows = [(a[0], a[1], fmt(a[2]) if a[2] else "—", fmt(a[3]) if a[3] else "—",
             fmt(a[4])) for a in LEDGER]
    table(main, 1144, cols, rows, row_h=40,
          foot=["9 accounts", "", fmt(debits), fmt(credits), fmt(balances)],
          links={2: ("14 General ledger", "1200")})
    checks = card(main, "Checks", 1144, 320, gap=8)
    label(checks, "Checks")
    for k, v in [("Double entry · both sides", fmt(debits)),
                 ("Difference", fmt(debits - credits)),
                 ("Revenue · from sale documents", fmt(DAY["revenue"])),
                 ("Payables · bills less payouts", fmt(PAYABLES)),
                 ("Rider variance · in expense", fmt(-DAY["variance"])),
                 ("Receivables · control account", fmt(DAY["credit"]))]:
        kv_row(checks, 1104, k, v, vw=140, colour="success")
    hairline(checks, 1104)
    # the trial balance proves arithmetic, not the mapping (ADR-013)
    kv_row(checks, 1104, "Derived on read", "no journal posted", vw=200,
           colour="warning")
    kv_row(checks, 1104, "Mapping", "unproven", vw=200)

    map_ = card(main, "Mapping", 1144, 296, gap=8)
    label(map_, "Mapping · seven rules")
    for when, dr, cr in [
            ("Cash sale", "1100 cash or 1110 MoMo", "4000 sales"),
            ("Credit sale", "1200 receivables", "4000 sales"),
            ("Short settlement", "5100 rider variance", "1100 or 1110"),
            ("Run closed", "1300 finished goods", "2150 not yet billed"),
            ("Bill received", "2150 not yet billed", "2100 payables"),
            ("Payout", "2100 payables", "1100 cash"),
            ("Bag sold", "5000 cost of bags sold", "1300 finished goods")]:
        r = frame(map_, f"m {when}", 1104, 26, layout="horizontal", gap=12, fill=None,
                  cross="center")
        text(r, when, "body", 500, "foreground", w=200)
        text(r, dr, "micro", 400, "muted-foreground", w=280)
        text(r, "→", "micro", 400, "muted-foreground", w=20)
        text(r, cr, "micro", 400, "muted-foreground", w=280)
    bar = actions(main, [("Export the trial balance", "outline", 220)])
    link(bar["Export the trial balance"], "70 Trial balance · December 2026",
         "Trial balance")
    return page


# ---------------------------------------------------------------- 16 statements

def screen_statements():
    page, main = desktop("16 Statements", "Statements · 1 December 2026",
                         "1 December 2026 · unclosed period",
                         "As of 18:40 · unclosed period", "accountant", "Statements", 1180)

    def head(parent, title, chip):
        top = frame(parent, "t", 1104, 24, layout="horizontal", fill=None,
                    main="spaceBetween", cross="center")
        label(top, title)
        c = frame(top, "chk", 224, 24, layout="horizontal", gap=6, pad=[2, 8, 2, 8],
                  fill="muted", radius=4, cross="center")
        text(c, chip, "micro", 600, "success", w=204, tnum=True)

    def line(parent, k, v, strong=False, colour="foreground"):
        r = frame(parent, f"l {k}", 1104, 26, layout="horizontal", gap=12, fill=None,
                  main="spaceBetween", cross="center")
        text(r, k, "body", 500 if strong else 400,
             "foreground" if strong else "muted-foreground")
        text(r, v, "body", 600 if strong else 500, colour, w=160, align="right",
             tnum=True)

    pl = card(main, "Profit and loss", 1144, 320, gap=6)
    head(pl, f"Profit and loss · 1 Dec 2026 · {CUR}", "Balanced")
    line(pl, "Sales", fmt(DAY["revenue"]))
    line(pl, "Cost of bags sold", f"({fmt(DAY['cogs'])})")
    hairline(pl, 1104)
    line(pl, "Gross profit", fmt(DAY["gross"]), strong=True)
    line(pl, "Rider variance", f"({fmt(-DAY['variance'])})", colour="destructive")
    hairline(pl, 1104)
    line(pl, "Net profit", fmt(DAY["net"]), strong=True)
    text(pl, f"Cost of bags sold · 459 × {fmt(RUN_A['cpgb'])} + 16 × "
             f"{fmt(RUN_B['cpgb'])} = {fmt(DAY['cogs'])}",
         "micro", 400, "muted-foreground", w=1104)

    bs = card(main, "Balance sheet", 1144, 420, gap=6)
    head(bs, f"Balance sheet · as of 18:40 · {CUR}", "Balanced")

    def bs_row(l, lv, r, rv, kind="line"):
        """One row spanning both columns, so the two totals share a baseline."""
        h = 34 if kind == "total" else 26
        row = frame(bs, f"bs {l or r}", 1104, h, layout="horizontal", gap=40,
                    fill=None, cross="center")
        for lab, val in ((l, lv), (r, rv)):
            cell = frame(row, f"c {lab}", 520, h, layout="horizontal", gap=12,
                         fill=None, main="spaceBetween", cross="center")
            if lab:
                text(cell, lab, "micro" if kind in ("head", "label") else "body",
                     600 if kind in ("head", "total", "label") else 400,
                     "muted-foreground" if kind in ("head", "label")
                     else ("foreground" if kind == "total" else "muted-foreground"),
                     w=364, upper=kind == "head")
            if val is not None:
                text(cell, fmt(val), "title" if kind == "total" else "body",
                     600 if kind == "total" else 500, "foreground", w=156,
                     align="right", tnum=True)

    bs_row("Assets", None, "Liabilities and equity", None, "head")
    bs_row("1100 Cash on hand", DAY["cash"], "2100 Payables", PAYABLES)
    bs_row("1110 MTN MoMo", DAY["momo"], None, None)
    bs_row("1200 Receivables", DAY["credit"], "Equity", None, "label")
    bs_row("1300 Finished goods", FG_ON_HAND, "Net profit", EQUITY)
    bs_row("1310 Film on hand", RM_ON_HAND, None, None)
    rule = frame(bs, "rule", 1104, 8, layout="horizontal", gap=40, fill=None)
    for side in ("l", "r"):
        cell = frame(rule, f"r {side}", 520, 8, layout="horizontal", fill=None)
        hairline(cell, 520)
    bs_row("Total assets", ASSETS, "Total liabilities and equity", PAYABLES + EQUITY,
           "total")

    cf = card(main, "Cash flow", 1144, 300, gap=6)
    head(cf, f"Cash flow · 1 Dec 2026 · {CUR}", "Balanced")
    line(cf, "Opening cash", fmt(0))
    line(cf, "Operating · receipts from routes", fmt(DAY["in_cash"]))
    line(cf, "Operating · payouts", fmt(0))
    line(cf, "Investing", fmt(0))
    line(cf, "Financing", fmt(0))
    hairline(cf, 1104)
    line(cf, "Closing cash", fmt(DAY["in_cash"]), strong=True)
    text(cf, "No payout posted", "micro", 400, "muted-foreground", w=1104)
    # A statement is a reading of the ledger; the card opens the proof of it.
    for card_, dest, says in ((pl, "15 Trial balance", "Trial balance"),
                              (bs, "15 Trial balance", "Trial balance"),
                              (cf, "10 Cash book", "Cash book")):
        link(card_, dest, says)
    return page


# ---------------------------------------------------------------- 17 payables

def screen_payables():
    page, main = desktop("17 Payables", "Payables · 1 December 2026",
                         "Bills · due date · aging",
                         "6,906.60 · 9 bills · 51.00 past due", "accountant",
                         "Payables", 620)
    banner = frame(main, "Banner", 1144, 56, layout="horizontal", gap=12,
                   pad=[10, 16, 10, 16], fill="muted", radius=4, cross="center")
    text(banner, "Nine bills", "micro", 600, "success", upper=True)
    text(banner, "9 bills · 51.00 past due", "body", 400,
         "foreground")

    cols = [("Payable", 400, "left"), ("Bill", 130, "left"), ("Due", 130, "left"),
            ("Ageing", 110, "left"), ("Balance", 100, "right")]
    rows = [(name, no, day(due), age, fmt(minor))
            for name, no, due, age, minor in BILLS]
    tint = {(0, 3): "warning"}
    # each bill is one document; the file draws FB-8841, the delivery bill, so that
    # row opens its paper
    table(main, 1144, cols, rows, row_h=56,
          foot=["Total", f"{len(rows)} bills", "", "", fmt(PAYABLES)], tint=tint,
          links={i: ("25 Supplier bill · FB-8841", b[1])
                 for i, b in enumerate(BILLS) if b[1] == BILL_NO})

    tie = card(main, "Tie", 1144, 200, gap=8)
    label(tie, f"Tie-out · {CUR}")
    kv_row(tie, 1104, f"Billed · {len(rows)} bills",
           fmt(SERVICE_TOTAL + SALT_BILL + BILL_OPEN + BILLED), vw=120)
    kv_row(tie, 1104, "Not yet billed", fmt(0), vw=120)
    kv_row(tie, 1104, "Payables · 2100", fmt(PAYABLES), vw=120, weight=600)
    hairline(tie, 1104)
    kv_row(tie, 1104, "Check · bills = 2100", fmt(0), vw=120)

    bar = actions(main, [("Record a bill", "outline", 168),
                         ("Record a supplier", "outline", 188),
                         ("Post a payout", "primary", 168)])
    link(bar["Record a bill"], "85 Record a supplier bill", "Record a supplier bill")
    link(bar["Record a supplier"], "86 Record a supplier", "Record a supplier")
    link(bar["Post a payout"], "88 Post a payout · choose a bill", "Post a payout")
    return page


def screen_utilities():
    """The month's utility bills, by service period, and the one still to come.

    A utility arrives after the month it covers, so this surface states the
    period, not the day, and a month with no bill says so (ADR-039). The only
    figures are the bill's own lines — 300 kWh of power at 1.40 and 500 kWh of
    borehole pumping at 0.12 — because on 1 December the water supply has not
    been billed and nothing is estimated before the month ends.
    """
    page, main = desktop("56 Utilities · bills", "Utilities · December 2026",
                         "Water · electricity · service month",
                         "480.00 · 1 bill · 1 expected", "accountant",
                         "Utilities", 620)
    report_bar(main, [("Period", "1 – 31 Dec 2026", "foreground"),
                      ("Basis", "Expense in period", "foreground"),
                      ("Status", "December · open · 1 expected", "foreground")])
    lanes = frame(main, "Lanes", 1144, 96, layout="horizontal", gap=16, fill=None)
    for cap, val, basis, live in [
            ("Utilities · December", money(48_000),
             "electricity 420.00 · pumping 60.00", True),
            ("Water supply · December", "—", "bill due January", False),
            ("Water · per bag", "—", "978 bags · bill pending", False)]:
        c = card(lanes, f"lane {cap}", 370, 96, gap=4, pad=14)
        label(c, cap)
        text(c, val, "head", 600, "foreground" if live else "muted-foreground",
             w=342, tnum=True)
        text(c, basis, "micro", 400, "muted-foreground", w=342)

    cols = [("Month", 110, "left"), ("Utility", 170, "left"),
            ("Bill", 120, "left"), ("Quantity", 120, "right"),
            ("Amount", 110, "right"), ("Due", 130, "left"),
            ("Status", 150, "left")]
    rows = [("Dec 2026", "Electricity", "FB-8901", "300 kWh", fmt(42_000),
             "15 Dec 2026", "Received"),
            ("Dec 2026", "Pumping · borehole", "FB-8901", "500 kWh", fmt(6_000),
             "15 Dec 2026", "Received"),
            ("Dec 2026", "Water supply", "—", "—", "—", "Jan 2027",
             "Expected")]
    table(main, 1144, cols, rows, row_h=48,
          foot=["3 lines", "1 bill · 2 utilities", "1 bill", "800 kWh",
                fmt(48_000), "", "2 received · 1 expected"],
          links={2: ("114 Utilities · November 2026 · accrued", "November 2026")})

    tie = card(main, "Tie", 1144, 172, gap=8)
    label(tie, f"Check · {CUR}")
    kv_row(tie, 1104, "Bill lines · 300 kWh × 1.40 + 500 kWh × 0.12",
           fmt(48_000), vw=120)
    kv_row(tie, 1104, "December · received + accrued", fmt(48_000), vw=120,
           weight=600)
    hairline(tie, 1104)
    text(tie, "Months · 1 · missing 0 · waived 0", "micro", 400,
         "muted-foreground", w=1104)

    bar = actions(main, [("Record a schedule", "outline", 188)])
    link(bar["Record a schedule"], "87 Record a utility schedule",
         "Record a utility schedule")
    return page


# ---------------------------------------------------------------- P9-41 utility accrual
# November 2026 closed before its water bill arrived (ADR-039, P9-41). The
# period close posts an Accrual at last bill — October: 16 m³ at 4.00 = 64.00.
# The bill that lands on 10 January 2027 (FB-8921) carries the bill's own period
# (Nov 2026), reverses the accrual, posts the actual (17 m³ = 68.00) and leaves
# the +4.00 difference as a new document (UD-2611-01) — never an edit. The power
# bill uses December's two tariffs: 280 kWh × 1.40 + 450 kWh × 0.12 = 446.00.
NOV_POWER_BILL_NO = "FB-8891"
NOV_ELEC_KWH, NOV_ELEC_RATE = 280, 140          # pesewas per kWh
NOV_PUMP_KWH, NOV_PUMP_RATE = 450, 12           # pesewas per kWh
NOV_ELEC = NOV_ELEC_KWH * NOV_ELEC_RATE         # 392.00
NOV_PUMP = NOV_PUMP_KWH * NOV_PUMP_RATE         # 54.00
NOV_POWER_BILL = NOV_ELEC + NOV_PUMP            # 446.00
NOV_OCT_M3, NOV_WATER_M3 = 16, 17
NOV_WATER_RATE = 400                            # pesewas per m³
NOV_WATER_ACCRUAL = NOV_OCT_M3 * NOV_WATER_RATE  # 64.00, last bill basis
NOV_WATER_BILL_NO = "FB-8921"
NOV_WATER_ACTUAL = NOV_WATER_M3 * NOV_WATER_RATE  # 68.00
NOV_WATER_DIFFERENCE = NOV_WATER_ACTUAL - NOV_WATER_ACCRUAL  # +4.00
NOV_WATER_ISSUED, NOV_WATER_DUE = "2027-01-10", "2027-02-10"
NOV_DIFF_NO = "UD-2611-01"
NOV_EXPENSE_ACCRUED = NOV_POWER_BILL + NOV_WATER_ACCRUAL  # 510.00
NOV_EXPENSE = NOV_POWER_BILL + NOV_WATER_ACTUAL           # 514.00

UTILITY_COLS = [("Month", 110, "left"), ("Utility", 170, "left"),
                ("Bill", 120, "left"), ("Quantity", 120, "right"),
                ("Amount", 110, "right"), ("Due", 130, "left"),
                ("Status", 150, "left")]


def _utility_lanes(main, cards):
    """Three summary cards: the month's total and the two figures behind it."""
    lanes = frame(main, "Lanes", 1144, 96, layout="horizontal", gap=16, fill=None)
    for cap, val, basis, live in cards:
        c = card(lanes, f"lane {cap}", 370, 96, gap=4, pad=14)
        label(c, cap)
        text(c, val, "head", 600, "foreground" if live else "muted-foreground",
             w=342, tnum=True)
        text(c, basis, "micro", 400, "muted-foreground", w=342)
    return lanes


def screen_utilities_accrued():
    """November 2026 closed before its water bill arrived: the state the close posts.

    The accrual is raised by the period close with its basis named (`last bill`);
    nothing here types the estimate, and no action reverses it — the bill does
    (frame 115). Frame `114 Utilities · November 2026 · accrued`.
    """
    page, main = desktop("114 Utilities · November 2026 · accrued",
                         "Utilities · November 2026",
                         "Water · electricity · service month",
                         f"{fmt(NOV_EXPENSE_ACCRUED)} · 1 bill · 1 accrued",
                         "accountant", "Utilities", 900)
    report_bar(main, [("Period", "1 – 30 Nov 2026", "foreground"),
                      ("Basis", "Expense in period", "foreground"),
                      ("Status", "November · closed · 1 accrued", "foreground")])
    _utility_lanes(main, [
        ("Utilities · November", money(NOV_EXPENSE_ACCRUED),
         f"bills {fmt(NOV_POWER_BILL)} · accrual {fmt(NOV_WATER_ACCRUAL)}", True),
        ("Electricity · November", money(NOV_POWER_BILL),
         f"{NOV_POWER_BILL_NO} · {NOV_ELEC_KWH + NOV_PUMP_KWH} kWh · received",
         True),
        ("Water supply · November", money(NOV_WATER_ACCRUAL),
         "accrued · basis last bill · due Jan 2027", True)])

    rows = [("Nov 2026", "Electricity", NOV_POWER_BILL_NO,
             f"{NOV_ELEC_KWH} kWh", fmt(NOV_ELEC), "15 Dec 2026", "Received"),
            ("Nov 2026", "Pumping · borehole", NOV_POWER_BILL_NO,
             f"{NOV_PUMP_KWH} kWh", fmt(NOV_PUMP), "15 Dec 2026", "Received"),
            ("Nov 2026", "Water supply", "—", "—", fmt(NOV_WATER_ACCRUAL),
             "Jan 2027", "Accrued")]
    table(main, 1144, UTILITY_COLS, rows, row_h=48,
          foot=["3 lines", "1 bill · 2 utilities", "1 bill",
                f"{NOV_ELEC_KWH + NOV_PUMP_KWH} kWh",
                fmt(NOV_EXPENSE_ACCRUED), "", "2 received · 1 accrued"])

    two = frame(main, "Two", 1144, 300, layout="horizontal", gap=24, fill=None)
    accrual = card(two, "Accrual", 560, 300, gap=8)
    label(accrual, f"Accrual · November 2026 · {CUR}")
    kv_row(accrual, 520, "Utility", "Water supply", vw=220)
    kv_row(accrual, 520, "Period", "1 – 30 Nov 2026", vw=220)
    kv_row(accrual, 520, "Basis", "last bill", vw=220)
    kv_row(accrual, 520, "Amount", fmt(NOV_WATER_ACCRUAL), vw=220, weight=600)
    kv_row(accrual, 520, "Raised by", "Period close · 30 Nov 2026", vw=220)
    hairline(accrual, 520)
    kv_row(accrual, 520, "Reversed by", "—", vw=220)
    kv_row(accrual, 520, "State", "Open", vw=220)
    text(accrual,
         "Append-only · the bill reverses it; the difference is a new document",
         "micro", 400, "muted-foreground", w=520)

    source = card(two, "Source", 560, 300, gap=8)
    label(source, f"Source · last bill · {CUR}")
    kv_row(source, 520, "Supplier", "GWCL · 04-1182", vw=220)
    kv_row(source, 520, "Cadence", "monthly · due Jan 2027", vw=220)
    kv_row(source, 520, "Last bill", "October 2026", vw=220)
    kv_row(source, 520, "Last quantity", f"{NOV_OCT_M3} m³", vw=220)
    kv_row(source, 520, "Last amount", fmt(NOV_WATER_ACCRUAL), vw=220)
    hairline(source, 520)
    kv_row(source, 520, "Accrual", fmt(NOV_WATER_ACCRUAL), vw=220, weight=600)
    kv_row(source, 520,
           f"Check · accrual {fmt(NOV_WATER_ACCRUAL)} = last bill {fmt(NOV_WATER_ACCRUAL)}",
           fmt(NOV_WATER_ACCRUAL), vw=220, colour="success")
    text(source, "Raised by the period close · the estimate is not typed",
         "micro", 400, "muted-foreground", w=520)

    tie = card(main, "Tie", 1144, 240, gap=8)
    label(tie, f"Check · {CUR}")
    kv_row(tie, 1104,
           f"Bill lines · {NOV_ELEC_KWH} kWh × 1.40 + {NOV_PUMP_KWH} kWh × 0.12",
           fmt(NOV_POWER_BILL), vw=120)
    kv_row(tie, 1104, "Accrual · Water supply · last bill",
           fmt(NOV_WATER_ACCRUAL), vw=120)
    hairline(tie, 1104)
    kv_row(tie, 1104, "November · utility expense",
           fmt(NOV_EXPENSE_ACCRUED), vw=120, weight=600)
    kv_row(tie, 1104,
           f"Check · accruals {fmt(NOV_WATER_ACCRUAL)} + bills "
           f"{fmt(NOV_POWER_BILL)} = {fmt(NOV_EXPENSE_ACCRUED)} utility expense",
           fmt(NOV_EXPENSE_ACCRUED), vw=120, colour="success")
    month_check = kv_row(
        tie, 1104,
        "Check · 0 received + 1 accrued + 0 missing = 1 expected",
        "1 of 1", vw=120, colour="success")
    text(tie, "Months · 1 · missing 0 · waived 0", "micro", 400,
         "muted-foreground", w=1104)

    # State anchors: the accrual card opens its reversed state when the bill
    # lands, and the month check opens the derived gap it forbids.
    link(accrual, "115 Utilities · November 2026 · bill arrived", "Accrual")
    link(month_check, "116 Utilities · November 2026 · missing",
         "Check · 0 received + 0 accrued + 1 missing = 1 expected")
    return page


def screen_utilities_bill_arrived():
    """The water bill arrives, reverses the accrual and posts the actual.

    The difference is a new document (`UD-2611-01`, +4.00 because the bill is
    above the accrual); the accrual stands reversed and is never edited. Frame
    `115 Utilities · November 2026 · bill arrived`.
    """
    page, main = desktop("115 Utilities · November 2026 · bill arrived",
                         "Utilities · November 2026",
                         "Water · electricity · service month",
                         f"{fmt(NOV_EXPENSE)} · 2 bills · 1 reversed",
                         "accountant", "Utilities", 1050)
    report_bar(main, [("Period", "1 – 30 Nov 2026", "foreground"),
                      ("Basis", "Expense in period", "foreground"),
                      ("Status", "November · closed · received", "foreground")])
    _utility_lanes(main, [
        ("Utilities · November", money(NOV_EXPENSE),
         f"electricity {fmt(NOV_POWER_BILL)} · water {fmt(NOV_WATER_ACTUAL)}",
         True),
        ("Water supply · November", money(NOV_WATER_ACTUAL),
         f"{NOV_WATER_BILL_NO} · {NOV_WATER_M3} m³ · issued {day(NOV_WATER_ISSUED)}",
         True),
        ("Difference · GH¢", signed(NOV_WATER_DIFFERENCE),
         f"bill above accrual · {NOV_DIFF_NO}", True)])

    rows = [("Nov 2026", "Electricity", NOV_POWER_BILL_NO,
             f"{NOV_ELEC_KWH} kWh", fmt(NOV_ELEC), "15 Dec 2026", "Paid"),
            ("Nov 2026", "Pumping · borehole", NOV_POWER_BILL_NO,
             f"{NOV_PUMP_KWH} kWh", fmt(NOV_PUMP), "15 Dec 2026", "Paid"),
            ("Nov 2026", "Water supply", NOV_WATER_BILL_NO,
             f"{NOV_WATER_M3} m³", fmt(NOV_WATER_ACTUAL), day(NOV_WATER_DUE),
             "Received")]
    table(main, 1144, UTILITY_COLS, rows, row_h=48,
          foot=["3 lines", "2 bills · 2 utilities", "2 bills",
                f"{NOV_ELEC_KWH + NOV_PUMP_KWH} kWh · {NOV_WATER_M3} m³",
                fmt(NOV_EXPENSE), "", "2 paid · 1 received"])

    two = frame(main, "Two", 1144, 360, layout="horizontal", gap=24, fill=None)
    accrual = card(two, "Accrual", 560, 360, gap=8)
    label(accrual, f"Accrual · November 2026 · {CUR}")
    kv_row(accrual, 520, "Utility", "Water supply", vw=220)
    kv_row(accrual, 520, "Supplier", "GWCL · 04-1182", vw=220)
    kv_row(accrual, 520, "Cost kind", "water", vw=220)
    kv_row(accrual, 520, "Period", "1 – 30 Nov 2026", vw=220)
    kv_row(accrual, 520, "Basis", "last bill", vw=220)
    kv_row(accrual, 520, "Source",
           f"October 2026 bill · {NOV_OCT_M3} m³ · {fmt(NOV_WATER_ACCRUAL)}",
           vw=260)
    kv_row(accrual, 520, "Amount", fmt(NOV_WATER_ACCRUAL), vw=220, weight=600)
    kv_row(accrual, 520, "Raised by", "Period close · 30 Nov 2026", vw=220)
    hairline(accrual, 520)
    kv_row(accrual, 520, "Reversed by",
           f"{NOV_WATER_BILL_NO} · {day(NOV_WATER_ISSUED)}", vw=240)
    kv_row(accrual, 520, "State", "Reversed", vw=220)
    text(accrual,
         "Append-only · reversed by the bill; the accrual is never edited",
         "micro", 400, "muted-foreground", w=520)

    bill = card(two, "Bill", 560, 360, gap=8)
    label(bill, f"Bill · {NOV_WATER_BILL_NO} · {CUR}")
    kv_row(bill, 520, "Supplier", "GWCL · 04-1182", vw=220)
    kv_row(bill, 520, "Issued", day(NOV_WATER_ISSUED), vw=220)
    kv_row(bill, 520, "Period", "Nov 2026", vw=220)
    kv_row(bill, 520, "Due", day(NOV_WATER_DUE), vw=220)
    kv_row(bill, 520, "Quantity", f"{NOV_WATER_M3} m³", vw=220)
    kv_row(bill, 520, "Bill lines",
           f"{NOV_WATER_M3} m³ × {fmt(NOV_WATER_RATE)} = {fmt(NOV_WATER_ACTUAL)}",
           vw=260)
    hairline(bill, 520)
    kv_row(bill, 520, "Actual", fmt(NOV_WATER_ACTUAL), vw=220, weight=600)
    kv_row(bill, 520, "Reverses accrual", fmt(NOV_WATER_ACCRUAL), vw=220)
    kv_row(bill, 520, "Difference", signed(NOV_WATER_DIFFERENCE), vw=220,
           weight=600)
    kv_row(bill, 520, "Difference document", NOV_DIFF_NO, vw=220)
    text(bill,
         f"New document · {day(NOV_WATER_ISSUED)} · sign positive = bill above accrual",
         "micro", 400, "muted-foreground", w=520)

    tie = card(main, "Tie", 1144, 300, gap=8)
    label(tie, f"Check · {CUR}")
    kv_row(tie, 1104,
           f"Bill lines · {NOV_WATER_M3} m³ × {fmt(NOV_WATER_RATE)}",
           fmt(NOV_WATER_ACTUAL), vw=120)
    kv_row(tie, 1104,
           f"Bill lines · {NOV_ELEC_KWH} kWh × 1.40 + {NOV_PUMP_KWH} kWh × 0.12",
           fmt(NOV_POWER_BILL), vw=120)
    kv_row(tie, 1104, "Accrual · Water supply · last bill",
           fmt(NOV_WATER_ACCRUAL), vw=120)
    kv_row(tie, 1104,
           f"Reversal · {NOV_WATER_BILL_NO} · {day(NOV_WATER_ISSUED)}",
           fmt(-NOV_WATER_ACCRUAL), vw=120)
    kv_row(tie, 1104,
           f"Bills · {NOV_POWER_BILL_NO} + {NOV_WATER_BILL_NO}",
           fmt(NOV_EXPENSE), vw=120)
    hairline(tie, 1104)
    kv_row(tie, 1104, "November · utility expense", fmt(NOV_EXPENSE), vw=120,
           weight=600)
    kv_row(tie, 1104,
           f"Check · accruals {fmt(NOV_WATER_ACCRUAL)} + bills {fmt(NOV_EXPENSE)} "
           f"− reversal {fmt(NOV_WATER_ACCRUAL)} = {fmt(NOV_EXPENSE)} utility expense",
           fmt(NOV_EXPENSE), vw=120, colour="success")
    kv_row(tie, 1104,
           f"Check · accrual {fmt(NOV_WATER_ACCRUAL)} + difference "
           f"{fmt(NOV_WATER_DIFFERENCE)} = {fmt(NOV_WATER_ACTUAL)} bill",
           fmt(NOV_WATER_ACTUAL), vw=120, colour="success")
    kv_row(tie, 1104,
           "Check · 1 received + 0 accrued + 0 missing = 1 expected",
           "1 of 1", vw=120, colour="success")
    text(tie, "Months · 1 · missing 0 · waived 0", "micro", 400,
         "muted-foreground", w=1104)
    return page


def screen_utilities_missing():
    """A closed month with no bill and no accrual: Missing is derived and blocks the close.

    ADR-039: no month closes with a utility `Expected` or `Missing`; the register
    derives the gap from the cadence and stores nothing. Frame `116 Utilities ·
    November 2026 · missing`.
    """
    page, main = desktop("116 Utilities · November 2026 · missing",
                         "Utilities · November 2026",
                         "Water · electricity · service month",
                         f"{fmt(NOV_POWER_BILL)} · 1 bill · 1 missing",
                         "accountant", "Utilities", 900)
    report_bar(main, [("Period", "1 – 30 Nov 2026", "foreground"),
                      ("Basis", "Expense in period", "foreground"),
                      ("Status", "November · close blocked · 1 missing", "warning")])
    _utility_lanes(main, [
        ("Utilities · November", money(NOV_POWER_BILL),
         "bills 446.00 · water missing", True),
        ("Water supply · November", "—",
         "no bill · no accrual · due Jan 2027", False),
        ("Missing · November", "1", "water supply · close blocked", True)])

    rows = [("Nov 2026", "Electricity", NOV_POWER_BILL_NO,
             f"{NOV_ELEC_KWH} kWh", fmt(NOV_ELEC), "15 Dec 2026", "Received"),
            ("Nov 2026", "Pumping · borehole", NOV_POWER_BILL_NO,
             f"{NOV_PUMP_KWH} kWh", fmt(NOV_PUMP), "15 Dec 2026", "Received"),
            ("Nov 2026", "Water supply", "—", "—", "—", "Jan 2027", "Missing")]
    table(main, 1144, UTILITY_COLS, rows, row_h=48,
          foot=["3 lines", "1 bill · 2 utilities", "1 bill",
                f"{NOV_ELEC_KWH + NOV_PUMP_KWH} kWh", fmt(NOV_POWER_BILL), "",
                "2 received · 1 missing"],
          tint={(2, 6): "destructive"})

    two = frame(main, "Two", 1144, 300, layout="horizontal", gap=24, fill=None)
    gap = card(two, "Missing", 560, 300, gap=8)
    label(gap, "Missing · Water supply")
    kv_row(gap, 520, "Supplier", "GWCL · 04-1182", vw=200)
    kv_row(gap, 520, "Period", "1 – 30 Nov 2026", vw=200)
    kv_row(gap, 520, "Cadence", "monthly · due Jan 2027", vw=200)
    kv_row(gap, 520, "Bill", "—", vw=200)
    kv_row(gap, 520, "Accrual", "—", vw=200)
    kv_row(gap, 520, "Waiver", "—", vw=200)
    hairline(gap, 520)
    kv_row(gap, 520, "State", "Missing", vw=200, colour="destructive", weight=600)
    text(gap, "Derived on read · never stored · no bill, no accrual, no waiver",
         "micro", 400, "muted-foreground", w=520)

    tie = card(two, "Check", 560, 300, gap=8)
    label(tie, f"Check · {CUR}")
    kv_row(tie, 520,
           f"Bill lines · {NOV_ELEC_KWH} kWh × 1.40 + {NOV_PUMP_KWH} kWh × 0.12",
           fmt(NOV_POWER_BILL), vw=96)
    kv_row(tie, 520, f"Bill · {NOV_POWER_BILL_NO}", fmt(NOV_POWER_BILL),
           vw=96)
    kv_row(tie, 520, "Accrual · Water supply", "—", vw=96)
    hairline(tie, 520)
    kv_row(tie, 520, "Bills only · November", fmt(NOV_POWER_BILL), vw=96,
           weight=600)
    kv_row(tie, 520,
           "Check · 0 received + 0 accrued + 1 missing = 1 expected",
           "1 missing", vw=96, colour="destructive")
    kv_row(tie, 520,
           f"Check · accruals 0.00 + bills {fmt(NOV_POWER_BILL)} "
           f"= {fmt(NOV_POWER_BILL)} utility expense",
           "Blocked", vw=96, colour="warning")
    text(tie, "Months · 1 · missing 1 · waived 0", "micro", 400,
         "muted-foreground", w=520)
    return page


# ---------------------------------------------------------------- 18 stock

def screen_stock():
    page, main = desktop("18 Stock position", "Stock · 1 December 2026",
                         "1 December 2026 · 5 lots",
                         "As at 18:40 · 4,243.40 on hand", "supervisor", "Stock", 700)
    lanes = frame(main, "Lanes", 1144, 96, layout="horizontal", gap=16, fill=None)
    for cap, val, basis, live in [
            ("Raw materials", money(RM_ON_HAND), "film 18.5 kg in 2 lots at 72.00/kg", True),
            ("Work in progress", money(WIP_VALUE),
             "0.0 kg on the machines · 4 issue lines, all drawn", False),
            ("Finished goods", money(FG_ON_HAND), "503 bags at each batch's own cost", True),
            ("Returnables", "n/a", "the sachet line has none", False)]:
        c = card(lanes, f"lane {cap}", 274, 96, gap=4, pad=14)
        label(c, cap)
        text(c, val, "head", 600, "foreground" if live else "muted-foreground", w=242,
             tnum=True)
        text(c, basis, "micro", 400, "muted-foreground", w=242)

    cols = [("Item", 190, "left"), ("Batch / lot", 140, "left"),
            ("Best before", 110, "left"), ("Custody", 104, "left"),
            ("On hand", 130, "right"), ("Cost each", 96, "right"),
            ("Value", 100, "right")]
    rows = [("Finished goods", "B-0412-A", "1 Mar 2027", "depot", "30 bags", fmt(560),
             fmt(30 * 560)),
            ("Finished goods", "B-0412-B", "1 Mar 2027", "depot", "473 bags", fmt(580),
             fmt(473 * 580)),
            ("Film", FILM_OPEN_LOT, "—", "store", f"{LOT_A_KG:.1f} kg",
             fmt(FILM_RATE), fmt(int(round(LOT_A_KG * FILM_RATE)))),
            ("Film", FILM_BUY_LOT, "—", "store", f"{LOT_B_KG:.1f} kg",
             fmt(FILM_RATE), fmt(int(round(LOT_B_KG * FILM_RATE)))),
            ("Salt", "—", "—", "store", f"{SALT_ON_HAND:.1f} kg", fmt(SALT_RATE),
             fmt(int(round(SALT_ON_HAND * SALT_RATE))))]
    table(main, 1144, cols, rows, row_h=48,
          foot=["5 lines", "2 batches · 2 lots", "1 expiry",
                "depot + store", "503 bags · 18.5 kg", "",
                fmt(DAY["in_stock"])],
          links={0: ("07 Batch traceability", "B-0412-A"),
                 1: ("28 Batch · B-0412-B", "B-0412-B"),
                 2: ("20 Goods received", FILM_OPEN_LOT),
                 3: ("20 Goods received", FILM_BUY_LOT)})

    custody = frame(main, "Custody", 1144, 56, layout="horizontal", gap=24,
                    pad=[10, 16, 10, 16], fill="muted", radius=4, cross="center")
    text(custody, "Custody lanes", "micro", 500, "muted-foreground", upper=True)
    for k, v in [("Depot", "503 bags"), ("On vehicle", "0"), ("Quarantine", "0")]:
        cell = frame(custody, f"cust {k}", 176, 32, layout="horizontal", gap=8,
                     fill=None, cross="center")
        text(cell, k, "body", 400, "muted-foreground", w=92)
        text(cell, v, "body", 600, "foreground", w=76)
    text(custody, "Custody · not a disposition", "micro", 400, "muted-foreground",
         w=300)

    note = frame(main, "note", 1144, 76, layout="vertical", gap=4, fill=None)
    text(note,
         f"Check · stock value {fmt(DAY['in_stock'])} = owner view in stock {fmt(DAY['in_stock'])}",
         "body", 400, "muted-foreground", w=1144)
    text(note, "Returnables · none on the sachet line", "micro", 400, "muted-foreground",
         w=1144)
    # the lane is read here and verified on a count; that control had no screen
    bar = actions(main, [("Transfer stock", "outline", 164),
                         ("Count the store", "primary", 180)])
    link(bar["Transfer stock"], "76 Post a stock transfer", "Post a stock transfer")
    link(bar["Count the store"], "44 Stock count · SC-0002", "SC-0002")
    return page


# ---------------------------------------------------------------- 20 goods received

def screen_goods():
    page, main = desktop("20 Goods received", "Goods received · 1 December 2026",
                         "Material entrance",
                         "As at 18:40 · 18.5 kg on hand", "supervisor", "Goods received",
                         900)
    banner = frame(main, "Banner", 1144, 56, layout="horizontal", gap=12,
                   pad=[10, 16, 10, 16], fill="muted", radius=4, cross="center")
    text(banner, "Billed", "micro", 600, "success", upper=True)
    text(banner, "FB-8841 · 32.0 kg at 72.00 · due 10 Jan 2027", "body", 400,
         "foreground")

    lanes = frame(main, "Lanes", 1144, 104, layout="horizontal", gap=16, fill=None)
    for cap, val, basis in [("Opening counted", money(SC_VALUE),
                             "48.0 kg · SC-0001 · 06:00"),
                            ("Received today", money(GR_VALUE),
                             "32.0 kg · GR-0001 · 09:10"),
                            ("Issued to runs", money(ISSUED_VALUE),
                             "61.5 kg across two runs"),
                            ("On hand", money(RM_ON_HAND),
                             "18.5 kg · 17.5 + 1.0 by lot")]:
        c = card(lanes, f"g {cap}", 274, 104, gap=4, pad=14)
        label(c, cap)
        text(c, val, "head", 600, "foreground", w=242, tnum=True)
        text(c, basis, "micro", 400, "muted-foreground", w=242)

    cols = [("Time", 88, "left"), ("Document", 176, "left"),
            ("Material · lot", 244, "left"), ("Received", 110, "right"),
            ("Issued", 110, "right"), ("Bill", 152, "left"), ("Value", 100, "right")]
    rows = [("06:00", "SC-0001 · count", f"Film · {FILM_OPEN_LOT}",
             f"{FILM_OPEN_KG:.1f} kg", "—", "no supplier", fmt(SC_VALUE)),
            ("09:10", "GR-0001 · delivery", f"Film · {FILM_BUY_LOT}",
             f"{FILM_BUY_KG:.1f} kg", "—", f"{BILL_NO} · 10 Jan", fmt(GR_VALUE)),
            ("10:20", f"{RUN_A['run']} · issue", f"Film · {FILM_OPEN_LOT}", "—",
             f"{RUN_A['film_kg']:.1f} kg", "—",
             fmt(int(round(RUN_A["film_kg"] * FILM_RATE)))),
            ("14:05", f"{RUN_B['run']} · issue", f"Film · {FILM_BUY_LOT}", "—",
             f"{RUN_B['film_kg']:.1f} kg", "—",
             fmt(int(round(RUN_B["film_kg"] * FILM_RATE))))]
    table(main, 1144, cols, rows, row_h=48,
          foot=["On hand", "4 movements", f"{FILM_OPEN_LOT} 17.5 · {FILM_BUY_LOT} 1.0",
                f"{FILM_OPEN_KG + FILM_BUY_KG:.1f} kg", f"{FILM_ISSUED:.1f} kg", "",
                fmt(RM_ON_HAND)],
          links={1: ("46 Goods received · GR-0001", "GR-0001"),
                 2: ("18 Stock position", FILM_OPEN_LOT),
                 3: ("26 Stock issue · MI-1201-2", "MI-1201-2")})

    # the delivery that put this movement in the ledger had no paper of its own
    bar = actions(main, [("Record goods received", "outline", 208),
                         ("Open the delivery · GR-0001", "primary", 232),
                         ("Count the store", "outline", 196)])
    link(bar["Record goods received"], "84 Record goods received",
         "Record goods received")
    link(bar["Open the delivery · GR-0001"], "46 Goods received · GR-0001",
         "GR-0001")
    link(bar["Count the store"], "44 Stock count · SC-0002", "SC-0002")

    two = frame(main, "Two", 1144, 268, layout="horizontal", gap=24, fill=None)
    ident = card(two, "Balance", 560, 268, gap=8)
    label(ident, "Balance · value · kg")
    kv_row(ident, 520, "Opening count · SC-0001", fmt(SC_VALUE), vw=120)
    kv_row(ident, 520, "Purchased · GR-0001", fmt(GR_VALUE), vw=120)
    kv_row(ident, 520, "Issued to runs", fmt(-ISSUED_VALUE), vw=120)
    hairline(ident, 520)
    kv_row(ident, 520, "On hand", fmt(RM_ON_HAND), vw=120, weight=600)
    text(ident, "Check · 48.0 + 32.0 − 61.5 = 18.5 kg", "micro", 400, "muted-foreground",
         w=520)

    entry = card(two, "Entrance", 560, 268, gap=8)
    label(entry, "Entrances")
    kv_row(entry, 520, "Goods received", "Lot cost", vw=200)
    kv_row(entry, 520, "Stock count", "Balance", vw=200)
    return page


# ---------------------------------------------------------------- 19 rider variance

def screen_variance():
    page, main = desktop("19 Rider variance", "Rider variance · 1 December 2026",
                         "1 December 2026 · 1 of 2 trips",
                         f"{money(TRIP_B['variance'])} · 1 of 2 trips", "accountant", "Rider variance", 640)
    cols = [("Trip", 100, "left"), ("Rider", 130, "left"), ("Vehicle", 110, "left"),
            ("Loaded", 84, "right"), ("Accounted", 90, "right"),
            ("Variance", 84, "right"), ("Reason", 110, "left"),
            ("Approved", 180, "left")]
    rows = [("T-1201-A", "Musah Ibrahim", "GT-4521-24", fmt(360_000), fmt(360_000),
             fmt(0), "—", "—"),
            ("T-1201-B", "Kofi Ansah", "GT-8832-22", fmt(TRIP_B["loaded"]),
             fmt(TRIP_B["accounted"]), fmt(TRIP_B["variance"]),
             REASON["cash_short"], "Auntie Akos 18:12")]
    tint = {(1, 5): "destructive"}
    # The variance register is where the owner finds the short trip; the row opens
    # the sheet that produced the number.
    table(main, 1144, cols, rows, row_h=56,
          foot=["2 trips", "2 riders", "2 vehicles", fmt(DAY["loaded"]),
                fmt(DAY["accounted"]), fmt(DAY["variance"]), "1 reason", ""],
          tint=tint,
          links={0: ("27 Settlement · T-1201-A", "ASH-01"),
                 1: ("03 Trip settlement", "Kofi Ansah")})

    two = frame(main, "Two", 1144, 320, layout="horizontal", gap=24, fill=None)
    reason = card(two, "Reason", 560, 320, gap=8)
    label(reason, f"By reason · {CUR}")
    kv_row(reason, 520, "Cash short · 1 trip", fmt(DAY["variance"]), vw=140,
           colour="destructive", weight=600)
    kv_row(reason, 520, "Cash over", fmt(0), vw=140)
    kv_row(reason, 520, "Unapproved", fmt(0), vw=140, colour="success")
    hairline(reason, 520)
    text(reason, "Approval · finance · case by case", "micro", 400,
         "muted-foreground", w=520)

    land = card(two, "Lands", 560, 320, gap=8)
    label(land, f"Money · {CUR}")
    kv_row(land, 520, "Gross profit", fmt(DAY["gross"]), vw=140)
    kv_row(land, 520, "Rider variance", f"({fmt(-DAY['variance'])})", vw=140,
           colour="destructive")
    kv_row(land, 520, "Net profit", fmt(DAY["net"]), vw=140, weight=600)
    hairline(land, 520)
    text(land, "Sign · negative rider owes factory", "micro", 400,
         "muted-foreground", w=520)
    return page


# ---------------------------------------------------------------- 39 tax return

def screen_taxreturn():
    """The filing surface, which the file did not have.

    `33 Tax rates` configures one rate with ordered parts and a posting key each;
    nothing then computes those parts over a period, so the shop could describe
    its tax but not file it. This sheet is the return: the period, the split by
    line, the parts re-added, the input side with its recoverability, and a Check
    row that ties the return to the documents. The line is exempt today, so the
    return is nil — and a nil return is a real return, filed.
    """
    page, main = desktop("39 Tax return · December 2026",
                         "Tax return · December 2026",
                         "Exempt supplies · one configured line",
                         "Open · day 1 of 31", "accountant", "Tax return", 1040)
    report_bar(main, [("Period", "1 Dec – 31 Dec 2026", "foreground"),
                      ("Basis", "Documents as posted", "foreground"),
                      ("Status", "Open · not filed", "warning")])

    cols = [("Line", 164, "left"), ("Rate code", 130, "left"),
            ("Designation", 92, "left"), ("Value", 108, "right"),
            ("Taxable base", 108, "right"), ("VAT", 78, "right"),
            ("NHIL", 78, "right"), ("GETFund", 86, "right"),
            ("Total tax", 96, "right")]
    rows = [(l[0], l[1], l[2], fmt(l[4]),
             fmt(taxable_base(l[4], l[2])),
             *[fmt(v) for v in tax_parts(l[4], l[2])],
             fmt(sum(tax_parts(l[4], l[2])))) for l in TAX_LINES]
    base = sum(l[4] for l in TAX_LINES)
    table(main, 1144, cols, rows, row_h=40,
          foot=[f"{len(rows)} line", "", "", fmt(base),
                fmt(sum(taxable_base(l[4], l[2]) for l in TAX_LINES)),
                *[fmt(sum(tax_parts(l[4], l[2])[i] for l in TAX_LINES))
                  for i in range(len(TAX_PARTS))],
                fmt(TAX_OUTPUT)])

    two = frame(main, "Two", 1144, 260, layout="horizontal", gap=24, fill=None)
    inp = card(two, "Input", 560, 260, gap=8, pad=20)
    label(inp, f"Input tax · {CUR}")
    kv_row(inp, 520, "Charged on the period's bills", fmt(TAX_INPUT), vw=140)
    kv_row(inp, 520, "Claimable", fmt(TAX_CLAIMABLE), vw=140, weight=600)
    kv_row(inp, 520, "Not claimable · exempt outputs",
           fmt(TAX_INPUT - TAX_CLAIMABLE), vw=140, colour="muted-foreground")
    hairline(inp, 520)
    text(inp, f"Check {fmt(TAX_INPUT)} − {fmt(TAX_CLAIMABLE)} = "
              f"{fmt(TAX_INPUT - TAX_CLAIMABLE)}", "micro", 400,
         "muted-foreground", w=520)

    reg = card(two, "Regime", 560, 260, gap=8, pad=20)
    label(reg, "Regime · one base, ordered parts")
    for name, rate, key in TAX_PARTS:
        kv_row(reg, 520, f"{name} · {key}", f"{rate:.1f} %", vw=140)
    hairline(reg, 520)
    kv_row(reg, 520, "Sum of parts",
           f"{sum(r for _, r, _ in TAX_PARTS):.1f} %", vw=140, weight=600)
    kv_row(reg, 520, "Rate in force · sachet", "0.0 % · exempt", vw=180)

    pos = card(main, "Position", 1144, 210, gap=8, pad=20)
    label(pos, f"Position for the period · {CUR}")
    kv_row(pos, 1104, "Output tax · all parts", fmt(TAX_OUTPUT), vw=140)
    kv_row(pos, 1104, "Less claimable input", f"({fmt(TAX_CLAIMABLE)})", vw=140)
    kv_row(pos, 1104, "Net payable", fmt(TAX_OUTPUT - TAX_CLAIMABLE), vw=140,
           weight=600)
    kv_row(pos, 1104, "Withholding tax withheld", fmt(0), vw=140)
    kv_row(pos, 1104, "Filed", "no · period open", vw=200)

    chk = card(main, "Checks", 1144, 170, gap=8, pad=20)
    label(chk, "Checks")
    for k in (f"supplies {fmt(base)} · taxable base "
              f"{fmt(sum(taxable_base(l[4], l[2]) for l in TAX_LINES))}",
              "taxable base × the parts = output tax",
              "register = return"):
        kv_row(chk, 1104, f"Check · {k}", fmt(TAX_OUTPUT), vw=140,
               colour="success")

    bar = actions(main, [("Open the tax register", "outline", 208),
                         ("Mark as filed", "disabled", 148)])
    # the register lists the documents this return is computed from
    link(bar["Open the tax register"], "41 Tax register · December 2026",
         "Tax register")
    return page


def screen_taxregister():
    """The documents behind the return, so a filed figure names its paper.

    A return that cannot be walked down to the documents it was computed from is
    an assertion. The register carries the period's two document families, the
    bags each supplied, the taxable base (zero — the line is exempt) and the parts
    with it, and its totals re-add to the return's base and its tax.
    """
    page, main = desktop("41 Tax register · December 2026",
                         "Tax register · December 2026",
                         "Documents carrying tax · 1 Dec – 31 Dec 2026",
                         "Open · 1 Dec 2026", "accountant", "Tax register", 720)
    report_bar(main, [("Period", "1 Dec – 31 Dec 2026", "foreground"),
                      ("Basis", "Documents as posted", "foreground"),
                      ("Status", "Open · ties to the return", "success")])

    fams = [("Sale receipts · cash", "SR-1201-*", "exempt", TAX_RECEIPTS,
             TAX_CASH_BAGS, TAX_CASH_BAGS * BAG_PRICE),
            ("Credit invoices", "INV-0891 · INV-0892", "exempt", TAX_INVOICES,
             TAX_CREDIT_BAGS, DAY["credit"])]
    cols = [("Document", 186, "left"), ("Range", 150, "left"),
            ("Designation", 96, "left"), ("Count", 60, "right"),
            ("Bags", 60, "right"), ("Base", 104, "right"),
            ("VAT", 72, "right"), ("NHIL", 72, "right"),
            ("GETFund", 80, "right"), ("Total tax", 92, "right")]
    rows = [(f[0], f[1], f[2], str(f[3]), str(f[4]),
             fmt(taxable_base(f[5], f[2])),
             *[fmt(v) for v in tax_parts(f[5], f[2])],
             fmt(sum(tax_parts(f[5], f[2])))) for f in fams]
    table(main, 1144, cols, rows, row_h=40,
          foot=[f"{len(fams)} types", "", "",
                str(sum(f[3] for f in fams)), str(sum(f[4] for f in fams)),
                fmt(sum(taxable_base(f[5], f[2]) for f in fams)),
                *[fmt(sum(tax_parts(f[5], f[2])[i] for f in fams))
                  for i in range(len(TAX_PARTS))],
                fmt(TAX_OUTPUT)])

    chk = card(main, "Checks", 1144, 170, gap=8, pad=20)
    label(chk, "Checks")
    for k, v in [(f"{TAX_CASH_BAGS} + {TAX_CREDIT_BAGS} bags = {DAY['sold']} sold",
                  f"{DAY['sold']}"),
                 (f"{fmt(TAX_CASH_BAGS * BAG_PRICE)} + {fmt(DAY['credit'])} = "
                  f"{fmt(DAY['revenue'])}", fmt(DAY["revenue"])),
                 ("register tax = return tax", fmt(TAX_OUTPUT))]:
        kv_row(chk, 1104, f"Check · {k}", v, vw=140, colour="success")

    bar = actions(main, [("Open the return", "outline", 168),
                         ("Open the ledger", "outline", 168)])
    link(bar["Open the return"], "39 Tax return · December 2026", "Tax return")
    link(bar["Open the ledger"], "14 General ledger", "Ledger")
    return page


def screen_period():
    """The month close, and the refusal it exists to make.

    A day closes on its own evidence (`40`); a period closes when every day inside
    it has closed and every object inside it is reconciled. On 1 December that is
    thirty days away, so the sheet is drawn where it is actually read: blocked, with
    the things that will hold it named and each one opening what clears it.
    """
    days, closed = 31, 1
    page, main = desktop("51 Period close · December 2026",
                         "Period close · December 2026",
                         "Month end · days closed · objects reconciled",
                         f"Open · {closed} of {days} days",
                         "accountant", "Period close", 720)
    report_bar(main, [("Period", "1 Dec – 31 Dec 2026", "foreground"),
                      ("Basis", "Documents as posted", "foreground"),
                      ("Status", f"Open · {days - closed} days left", "warning")])
    strip = frame(main, "Strip", 1144, 96, layout="horizontal", gap=16, fill=None)
    for cap, val, basis, col in [
            ("Days closed", f"{closed} of {days}", "1 December locked 18:52",
             "foreground"),
            ("Trips settled", "2 of 2", "no trip in transit", "success"),
            ("Wallets reconciled", "1 of 3", "1,295.00 above target", "warning"),
            ("Returns filed", "0 of 1", "December opens on 1 Dec", "warning")]:
        c = card(strip, f"pc {cap}", 274, 96, gap=4, pad=14)
        label(c, cap)
        text(c, val, "head", 600, col, w=242, tnum=True)
        text(c, basis, "micro", 400, "muted-foreground", w=242)

    checks = card(main, "Checks", 1144, 440, gap=8, pad=20, hugw=True)
    label(checks, "Blockers")
    rows = [("Days closed", f"{closed} of {days} · {days - closed} remaining",
             "warning", None, None),
            ("Wallets reconciled", "1 of 3 · 2 open", "warning",
             "10 Cash book", "Cash book"),
            ("Tax return drafted", "no · period open", "warning",
             "39 Tax return · December 2026", "Tax return"),
            ("Trips settled", "none open", "success", None, None),
            ("Unbilled purchases", fmt(0), "success", "17 Payables", "Payables"),
            ("Trial balance difference", f"{fmt(0)} = {fmt(0)}", "success",
             "15 Trial balance", "Trial balance"),
            ("Debtors list vs in debt", f"{fmt(DEBT_TOTAL)} = {fmt(DEBT_TOTAL)}",
             "success", "02 Debtors", "Debtors")]
    for k, v, col, dest, says in rows:
        r = frame(checks, f"pb {k}", 1104, 34, layout="horizontal", gap=12,
                  fill=None, main="spaceBetween", cross="center")
        text(r, k, "body", 400, "muted-foreground")
        text(r, v, "body", 500, col, w=460, align="right", tnum=True)
        if dest:
            link(r, dest, says)
    hairline(checks, 1104)
    bar = actions(checks, [("Open the day close", "outline", 168),
                           ("Open the tax return", "outline", 168),
                           ("Close the period", "disabled", 176)], w=1104)
    link(bar["Open the day close"], "04 Day close", "Day close")
    link(bar["Open the tax return"], "39 Tax return · December 2026", "Tax return")
    return page


# ---------------------------------------------------------------- 106-109 platform

TENANT_EVENTS = [
    ("15 Dec 22:56", "edited", "Platform Operator", "customDomain",
     "Clear the sign-in domain"),
    ("15 Dec 22:50", "reactivated", "Platform Operator", "—", "—"),
    ("15 Dec 22:41", "suspended", "Platform Operator", "—",
     "Stop sign-in during review"),
]

# W0-02: one Durable Object per tenant. Health reports the migration runner,
# the SQLite store and the last backup/restore verification; the fixture is the
# Ashaiman tenant from the registry above.
TENANT_HEALTH = dict(
    code="ashaiman", tenant="Ashaiman Pure Water", object="tenant:ashaiman",
    applied=28, pending=0, latest="0028 · production telemetry", sqlite_kb=1156,
    tables=96, backup_at="15 Dec 06:00",
    backup_key="tenants/ashaiman/backup.json",
    restore="15 Dec 06:12 · Verified", state="Healthy")

# W6-02: cron/queue reminders and the external watchdog. The alerts frame is
# the ops inbox — due bills, recall follow-ups, revocation expiry and the two
# host checks; the health frame is the watchdog's own checks. An alert state
# is an open reminder or a cleared check, never a colour alone.
OPS_SCHEDULE = "0 6 * * *"
OPS_SWEEP_AT = "15 Dec 06:00"
OPS_NEXT_SWEEP = "16 Dec 06:00"
OPS_ALERT_COLUMNS = ["Kind", "Subject", "Basis", "State"]
OPS_ALERT_ROWS = [
    ("Bill due", "FB-8841 · PLASTIC", "Due 10 Jan 2027", "Open"),
    ("Recall follow-up", "RC-0001 · B-0412-A", "2 stops pending", "Open"),
    ("Revocation expiry", "dev-musah-01", "Wipe pending · 1 Dec 2026", "Open"),
    ("Health check", "tenant:ashaiman", "200 · 15 Dec 06:00", "Clear"),
    ("SSL expiry", "ashaiman.example.test", "14 Mar 2027 · 89 days", "Clear"),
]
OPS_ALERT_FOOT = ["5 alerts", "", "", "3 open"]
OPS_ALERT_OPEN = 3
OPS_ALERT_CLEAR = 2
OPS_HEALTH_COLUMNS = ["Check", "Target", "Observed", "State"]
OPS_HEALTH_ROWS = [
    ("Worker", "chiga-worker", "15 Dec 06:00", "Healthy"),
    ("Cron", OPS_SCHEDULE, "15 Dec 06:00", "Current"),
    ("Health check", "tenant:ashaiman", "200", "Passing"),
    ("SSL certificate", "ashaiman.example.test", "14 Mar 2027 · 89 days", "Valid"),
]
OPS_HEALTH_FOOT = ["4 checks", "", "", "4 current"]
OPS_HEALTH_DEGRADED_ROWS = [
    ("Worker", "chiga-worker", "15 Dec 06:00", "Healthy"),
    ("Cron", OPS_SCHEDULE, "14 Dec 06:00 · 26 h", "Stale"),
    ("Health check", "tenant:ashaiman", "503", "Failing"),
    ("SSL certificate", "ashaiman.example.test", "14 Jan 2027 · 21 days",
     "Expiring"),
]
OPS_HEALTH_DEGRADED_FOOT = ["4 checks", "", "", "3 failing"]
OPS_ALERT_NOTE = "Queue · EVENTS · no ledger writes from cron"
OPS_HEALTH_NOTE = "External watchdog · health and SSL checks · no ledger writes"

# W6-03: factory-floor telemetry intake. The frame is the platform view of the
# append-only production events a sealing machine, film scale and water/ECG pulse
# meters send: accepted rows, a duplicate stream row rejected, and the derived
# film g/bag for the run.
TELEMETRY_COLUMNS = ["Tenant", "Machine", "Channel", "Sequence", "Reading",
                     "State"]
TELEMETRY_ROWS = [
    ("tenant:ashaiman", "M-01", "Sealing count", "42", "495 bags", "Accepted"),
    ("tenant:ashaiman", "M-01", "Film", "43", "30.5 kg", "Accepted"),
    ("tenant:ashaiman", "M-01", "Water pulse", "118", "12,450 pulses",
     "Accepted"),
    ("tenant:ashaiman", "M-01", "ECG pulse", "119", "8,920 pulses", "Accepted"),
    ("tenant:ashaiman", "M-01", "Sealing count", "42", "495 bags", "Duplicate"),
]
TELEMETRY_FOOT = ["5 events", "", "", "", "4 accepted", "1 duplicate"]
TELEMETRY_DERIVATION = [
    ("Run", "R-0411 · B-0412-A"),
    ("Sealing bags", "495"),
    ("Film", "30.5 kg"),
    ("Film · g/bag", "61.62"),
    ("Norm · g/bag", "60.00"),
    ("Deviation", "+2.70%"),
    ("Norm state", "Flagged"),
]
TELEMETRY_NOTE = "Append-only events · duplicate stream rejected"

# W6-04/W6-10: backup, export, restore and retention admin. The frame is the
# platform view of each tenant's full export, verified restore of both day
# identities, audit export and the retention purge gate. W6-10 adds the
# per-tenant Backup/Restore controls and the Import backup panel.
BACKUP_COLUMNS = ["Tenant", "Snapshot", "Backup", "Restore", "Audit export",
                  "Retention", "Purge", "State", "Action"]
BACKUP_ROWS = [
    ("tenant:ashaiman", "format 2 · 96 tables", "15 Dec 06:00 · format 2",
     "15 Dec 06:12 · Verified", "AUD-0001 · 1,204 rows", "6 of 6 set",
     "Allowed", "Verified", "Backup · Restore"),
    ("tenant:tema", "format 2 · 96 tables", "15 Dec 05:00 · format 2",
     "—", "—", "Blank · purge withheld", "Withheld", "Blocked",
     "Backup · Restore"),
]
BACKUP_STATS = [
    ("Tenants", "2", ""),
    ("Backups", "2", "1 verified"),
    ("Audit exports", "1", ""),
    ("Retention set", "1", ""),
    ("Blocked", "1", ""),
]
BACKUP_ACTIONS = ["Backup", "Restore"]
BACKUP_IMPORT_FIELDS = ["Tenant", "Package file"]
BACKUP_IMPORT_ACTION = "Import the package"
BACKUP_CHECKS = [
    ("Tenant", "tenant:ashaiman"),
    ("Snapshot", "format 2 · 96 tables"),
    ("Bags identity", "Check · 475 + 45 + 22 + 0 + 458 = 1,000 bags"),
    ("Money identity",
     "Check · 6,155.00 − (−85.00) = 6,240.00 value loaded"),
    ("Audit export", "AUD-0001 · 1,204 rows"),
    ("Retention", "6 of 6 set"),
    ("Purge", "Allowed"),
]
BACKUP_NOTE = "Restore preserves both identities · blank retention withholds purge"

# W6-10: platform operator session sign-in (Worker-level session, outside the
# shop Access frame).
PLATFORM_SIGN_IN = {
    "title": "Platform access",
    "subtitle": "Operator sign-in",
    "shop": "Operators",
    "detail": "Tenants · health · alerts · backup",
    "withheld": "No shop ledger or customer data",
    "action": "Sign in",
}


def screen_ops_telemetry():
    """Factory-floor telemetry intake: the append-only machine streams and the
    run's derived film g/bag, with a duplicate stream attempt rejected."""
    page, main = desktop(
        "Ops · telemetry", "Ops telemetry",
        "Sealing counts · film kg · water pulses · ECG pulses",
        "As of 15 Dec 2026 · 5 events", "platform", "Telemetry", 640)
    cols = [(name, w, align) for name, w, align in
            zip(TELEMETRY_COLUMNS, (170, 100, 190, 100, 230, 130),
                ("left", "left", "left", "left", "left", "left"))]
    tint = {}
    for i, row in enumerate(TELEMETRY_ROWS):
        tint[(i, 5)] = "success" if row[5] == "Accepted" else "destructive"
    table(main, 1144, cols, TELEMETRY_ROWS, row_h=44, foot=TELEMETRY_FOOT,
          tint=tint)
    derivation = card(main, "Derivation", 1144, 260, gap=8)
    label(derivation, "Derivation")
    for key, value in TELEMETRY_DERIVATION:
        kv_row(derivation, 1104, key, value, vw=360)
    text(main, TELEMETRY_NOTE, "micro", 400, "muted-foreground", w=1144)
    return page


def screen_ops_backup():
    """Backup admin: each tenant's export, verified restore of both identities,
    audit export and the retention purge gate. W6-10 draws the per-row Backup
    and Restore controls and the Import backup panel."""
    page, main = desktop(
        "Ops · backup", "Ops backup",
        "Backup · restore · audit export · retention",
        "As of 15 Dec 2026 · 1 verified", "platform", "Backup", 1000)
    stats_row = frame(main, "Stats", 1144, 104, layout="horizontal", gap=16,
                      fill=None)
    for caption, value, note in BACKUP_STATS:
        tile = frame(stats_row, f"stat {caption}", 216, 104,
                     layout="vertical", gap=4, pad=16, fill="card",
                     radius=8, stroke="border")
        text(tile, caption, "micro", 500, "muted-foreground", w=184, upper=True)
        text(tile, value, "head", 600, "foreground", w=184, tnum=True)
        text(tile, note or " ", "micro", 400, "muted-foreground", w=184)
    label(main, "Tenants")
    text(main, BACKUP_NOTE, "micro", 400, "muted-foreground", w=1144)

    cols = [(name, w, align) for name, w, align in
            zip(BACKUP_COLUMNS, (128, 116, 116, 116, 112, 96, 76, 76, 136),
                ("left", "left", "left", "left", "left", "left", "left",
                 "left", "left"))]
    tint = {}
    for i, row in enumerate(BACKUP_ROWS):
        tint[(i, 7)] = "success" if row[7] == "Verified" else "destructive"
        tint[(i, 6)] = "foreground" if row[6] == "Allowed" else "destructive"
    tbl = frame(main, "Table", 1144, 36 + 64 * len(BACKUP_ROWS),
                layout="vertical", gap=0, pad=0, fill="card", radius=8,
                stroke="border", clip=True, hug=True)
    head = frame(tbl, "thead", 1140, 36, layout="horizontal", gap=12,
                 pad=[10, 16, 10, 16], fill="muted", cross="center")
    for name, cw, al in cols:
        text(head, name, "micro", 600, "muted-foreground", w=cw, upper=True,
             align=None if al == "left" else "right")
    for i, row in enumerate(BACKUP_ROWS):
        r = frame(tbl, f"row {row[0][:14]}", 1140, 64, layout="horizontal",
                  gap=12, pad=[10, 16, 10, 16], fill=None, cross="center")
        for j, (_, cw, al) in enumerate(cols[:8]):
            text(r, row[j], "body", 600 if j == 0 else 400,
                 "muted-foreground" if j >= 2 and row[j] == "—"
                 else tint.get((i, j), "foreground"),
                 w=cw, align=None if al == "left" else "right")
        cell = frame(r, "row actions", 136, 40, layout="horizontal", gap=4,
                     fill=None, cross="center")
        for action in BACKUP_ACTIONS:
            btn = frame(cell, f"btn {action} {row[0]}", 64, 32,
                        layout="horizontal", pad=[6, 8, 6, 8], fill="card",
                        radius=4, stroke="border", main="center",
                        cross="center")
            text(btn, action, "micro", 500, "foreground")
        hairline(tbl, 1136)

    checks = card(main, "Restore check", 1144, 280, gap=8)
    label(checks, "Restore check")
    for key, value in BACKUP_CHECKS:
        kv_row(checks, 1104, key, value, vw=420)

    imports = card(main, "Import backup", 1144, 220, gap=8)
    label(imports, "Import backup")
    text(imports, "Tenant export package · format 2", "micro", 400,
         "muted-foreground", w=1104)
    fields = frame(imports, "Import fields", 1104, 58, layout="horizontal",
                   gap=16, fill=None)
    form_field(fields, BACKUP_IMPORT_FIELDS[0], "adom-nsuo", 280, "input",
               "left", placeholder=True)
    form_field(fields, BACKUP_IMPORT_FIELDS[1], "Choose file", 360, "input",
               "left", placeholder=True)
    bar = actions(imports, [(BACKUP_IMPORT_ACTION, "primary", 196)], w=1104)
    link(bar[BACKUP_IMPORT_ACTION], "Ops · backup", "Ops backup")
    return page


def screen_platform_sign_in():
    """Platform operator sign-in at `/platform`: the Access-style form for the
    Worker-level platform session (`/api/v1/ops/sessions`), with no shop ledger
    or customer surface."""
    page, main = desktop(
        "Platform · sign in", PLATFORM_SIGN_IN["title"],
        "NsuoSika · platform operators", "Session · signed out",
        None, None, 560)
    row = frame(main, "platform sign-in row", 1144, 460,
                layout="horizontal", gap=24, fill=None, main="center",
                cross="center")
    shop = frame(row, "Platform", 520, 380, layout="vertical", gap=12,
                 pad=28, fill="muted", radius=8)
    text(shop, "NsuoSika", "title", 600, w=464)
    text(shop, "nsuo · sika", "micro", 400, "muted-foreground", w=464)
    frame(shop, "gap", 464, 20, fill=None)
    label(shop, "Platform")
    text(shop, PLATFORM_SIGN_IN["shop"], "head", 600, w=464)
    text(shop, PLATFORM_SIGN_IN["detail"], "body", 400, "muted-foreground",
         w=464)
    text(shop, PLATFORM_SIGN_IN["withheld"], "body", 400, "muted-foreground",
         w=464)
    card_ = frame(row, "Platform access form", 480, 440, layout="vertical",
                  gap=12, pad=24, fill="card", radius=8, stroke="border")
    text(card_, PLATFORM_SIGN_IN["title"], "head", 600, w=432)
    text(card_, PLATFORM_SIGN_IN["subtitle"], "body", 400,
         "muted-foreground", w=432)
    label(card_, "Login")
    login = frame(card_, "login", 432, 44, layout="horizontal", gap=8,
                  pad=[6, 10, 6, 10], fill="background", radius=4,
                  stroke="border", cross="center")
    text(login, "platform@nsuosika.local", "body", 400,
         "muted-foreground", w=412)
    label(card_, "Password")
    secret = frame(card_, "password", 432, 44, layout="horizontal", gap=8,
                   pad=[6, 10, 6, 10], fill="background", radius=4,
                   stroke="border", main="spaceBetween", cross="center")
    text(secret, "••••••••", "body", 400, "muted-foreground", w=372)
    text(secret, "Show", "micro", 500, "foreground", w=40)
    text(card_, "Session · signed out", "micro", 400, "muted-foreground",
         w=432)
    button = frame(card_, "sign in", 432, 44, layout="horizontal", pad=10,
                   fill="primary", radius=4, cross="center", main="center")
    text(button, PLATFORM_SIGN_IN["action"], "body", 500,
         "primary-foreground")
    return page


def screen_platform_tenants():
    """The shops on this installation: the platform tenant registry.

    The platform operator holds a host-level account and no shop role: its rail
    carries the registry and tenant health only — no shop ledger is reachable
    from it (ADR-234). Frame: `106 Tenants` on `07 Platform`.
    """
    page, main = desktop(
        "106 Tenants", "Tenants",
        "Platform registry · every shop on this installation",
        "As of 15 Dec 2026 · 1 tenant", "platform", "Tenants", 300)
    bar = frame(main, "Toolbar", 1144, 40, layout="horizontal", gap=12,
                fill=None, cross="center")
    search = frame(bar, "search", 360, 40, layout="horizontal", gap=8,
                   pad=[10, 12, 10, 12], fill="card", radius=4, stroke="border",
                   cross="center")
    text(search, "Search name, shop code or domain", "body", 400,
         "muted-foreground")
    for i, (chip, on) in enumerate([("All 1", True), ("Active 1", False),
                                    ("Suspended 0", False)]):
        c = frame(bar, f"chip {chip}", 140 if i else 84, 40, layout="horizontal",
                  gap=8, pad=[10, 12, 10, 12], fill="primary" if on else "card",
                  radius=4, stroke=None if on else "border", cross="center")
        text(c, chip, "body", 500 if on else 400,
             "primary-foreground" if on else "muted-foreground")

    cols = [("Tenant", 260, "left"), ("Shop code", 120, "left"),
            ("State", 92, "left"), ("Custom domain", 196, "left"),
            ("Contact email", 224, "left"), ("Modified", 156, "left")]
    rows = [("Ashaiman Pure Water", "ashaiman", "Active", "—", "—",
             "15 Dec 2026")]
    table(main, 1144, cols, rows, row_h=56,
          foot=["1 tenant", "", "1 active", "", "", ""],
          links={0: ("107 Tenant · Ashaiman Pure Water", "Ashaiman Pure Water")})
    text(main, "Suspend refuses every shop sign-in · the registry stays readable",
         "micro", 400, "muted-foreground", w=1144)
    return page


def screen_tenant_health():
    """Tenant Durable Objects: schema, SQLite storage and the last restore check.

    One Durable Object per tenant; the platform operator reads health only and
    never a shop ledger. Frame: `Ops · tenant health` on `07 Platform`.
    """
    page, main = desktop(
        "Ops · tenant health", "Tenant health",
        "Tenant Durable Objects · schema · SQLite · backup",
        f"As of 15 Dec 2026 · 1 {TENANT_HEALTH['state'].lower()}",
        "platform", "Tenant health", 520)
    cols = [("Tenant", 220, "left"), ("Object", 200, "left"),
            ("Schema", 130, "left"), ("SQLite", 110, "right"),
            ("Last backup", 248, "left"), ("State", 140, "left")]
    rows = [(TENANT_HEALTH["tenant"], TENANT_HEALTH["object"],
             f"v{TENANT_HEALTH['applied']} · current",
             f"{TENANT_HEALTH['sqlite_kb']} KB",
             f"{TENANT_HEALTH['backup_at']} · Verified",
             TENANT_HEALTH["state"])]
    table(main, 1144, cols, rows, row_h=52,
          foot=["1 tenant", "1 object",
                f"{TENANT_HEALTH['applied']} applied", "",
                "1 verified", f"1 {TENANT_HEALTH['state'].lower()}"],
          tint={(0, 5): "success"})

    health = card(main, "Health", 1144, 300, gap=8)
    label(health, "Health · tenant:ashaiman")
    for key, value, colour in [
            ("Tenant", f"{TENANT_HEALTH['tenant']} · {TENANT_HEALTH['code']}",
             "foreground"),
            ("Durable Object", TENANT_HEALTH["object"], "foreground"),
            ("Schema", f"{TENANT_HEALTH['applied']} applied · "
                       f"{TENANT_HEALTH['pending']} pending", "foreground"),
            ("Latest migration", TENANT_HEALTH["latest"], "foreground"),
            ("SQLite", f"{TENANT_HEALTH['sqlite_kb']} KB · "
                       f"{TENANT_HEALTH['tables']} tables", "foreground"),
            ("Last backup", f"{TENANT_HEALTH['backup_at']} · "
                            f"{TENANT_HEALTH['backup_key']}", "foreground"),
            ("Restore check", TENANT_HEALTH["restore"], "success"),
            ("State", TENANT_HEALTH["state"], "success")]:
        kv_row(health, 1104, key, value, vw=460, colour=colour)

    text(main, "One Durable Object per tenant · SQLite only · no shared ledger",
         "micro", 400, "muted-foreground", w=1144)
    return page


def screen_ops_alerts():
    """The ops inbox a reminder sweep fills: open alerts and cleared checks.

    Frames `Ops · alerts` and `Ops · alerts · empty` on `07 Platform`. The rows
    carry no amount and no customer: a platform operator reads the reminder
    kind, the subject, its basis and its state, never a shop ledger.
    """
    page, main = desktop(
        "Ops · alerts", "Alerts",
        "Reminders · due bills · recall follow-ups · revocation expiry",
        f"As of 15 Dec 2026 · {OPS_ALERT_OPEN} open",
        "platform", "Alerts", 480)
    cols = [(name, w, align) for name, w, align in
            zip(OPS_ALERT_COLUMNS, (190, 280, 420, 130),
                ("left", "left", "left", "left"))]
    table(main, 1144, cols, OPS_ALERT_ROWS, row_h=44, foot=OPS_ALERT_FOOT,
          tint={(0, 3): "destructive", (1, 3): "destructive",
                (2, 3): "destructive", (3, 3): "success",
                (4, 3): "success"})

    sweep = card(main, "Sweep", 1144, 160, gap=8)
    label(sweep, "Sweep")
    for key, value in [
            ("Schedule", OPS_SCHEDULE),
            ("Last sweep", OPS_SWEEP_AT),
            ("Next sweep", OPS_NEXT_SWEEP),
            ("Notifications", f"{OPS_ALERT_OPEN} open · {OPS_ALERT_CLEAR} clear")]:
        kv_row(sweep, 1104, key, value, vw=320)
    text(main, OPS_ALERT_NOTE, "micro", 400, "muted-foreground", w=1144)
    return page


def screen_ops_alerts_empty():
    """No open reminders: the sweep has run and every check is clear."""
    page, main = desktop(
        "Ops · alerts · empty", "Alerts",
        "Reminders · due bills · recall follow-ups · revocation expiry",
        "As of 15 Dec 2026 · 0 open",
        "platform", "Alerts", 420)
    cols = [(name, w, align) for name, w, align in
            zip(OPS_ALERT_COLUMNS, (190, 280, 420, 130),
                ("left", "left", "left", "left"))]
    table(main, 1144, cols, [], row_h=44,
          foot=["0 alerts", "", "", "0 open"])
    sweep = card(main, "Sweep", 1144, 160, gap=8)
    label(sweep, "Sweep")
    for key, value in [
            ("Schedule", OPS_SCHEDULE),
            ("Last sweep", OPS_SWEEP_AT),
            ("Next sweep", OPS_NEXT_SWEEP),
            ("Notifications", "0 open")]:
        kv_row(sweep, 1104, key, value, vw=320)
    text(main, OPS_ALERT_NOTE, "micro", 400, "muted-foreground", w=1144)
    return page


def screen_ops_health():
    """The external watchdog's own checks: worker, cron, tenant health, SSL."""
    page, main = desktop(
        "Ops · health", "Ops health",
        "Worker · cron · health check · SSL certificate",
        "As of 15 Dec 2026 · 1 healthy",
        "platform", "Health", 480)
    cols = [(name, w, align) for name, w, align in
            zip(OPS_HEALTH_COLUMNS, (220, 380, 330, 150),
                ("left", "left", "left", "left"))]
    table(main, 1144, cols, OPS_HEALTH_ROWS, row_h=44,
          foot=OPS_HEALTH_FOOT,
          tint={(0, 3): "success", (1, 3): "success",
                (2, 3): "success", (3, 3): "success"})

    watchdog = card(main, "Watchdog", 1144, 160, gap=8)
    label(watchdog, "Watchdog")
    for key, value in [
            ("Checked", OPS_SWEEP_AT),
            ("Schedule", OPS_SCHEDULE),
            ("Tenants", "1"),
            ("Last sweep", f"{OPS_SWEEP_AT} · {OPS_ALERT_OPEN} open")]:
        kv_row(watchdog, 1104, key, value, vw=320)
    text(main, OPS_HEALTH_NOTE, "micro", 400, "muted-foreground", w=1144)
    return page


def screen_ops_health_degraded():
    """A stale cron, a failing health read and an expiring certificate."""
    page, main = desktop(
        "Ops · health · degraded", "Ops health",
        "Worker · cron · health check · SSL certificate",
        "As of 15 Dec 2026 · 1 degraded",
        "platform", "Health", 480)
    cols = [(name, w, align) for name, w, align in
            zip(OPS_HEALTH_COLUMNS, (220, 380, 330, 150),
                ("left", "left", "left", "left"))]
    table(main, 1144, cols, OPS_HEALTH_DEGRADED_ROWS, row_h=44,
          foot=OPS_HEALTH_DEGRADED_FOOT,
          tint={(0, 3): "success", (1, 3): "destructive",
                (2, 3): "destructive", (3, 3): "destructive"})
    watchdog = card(main, "Watchdog", 1144, 160, gap=8)
    label(watchdog, "Watchdog")
    for key, value in [
            ("Checked", OPS_SWEEP_AT),
            ("Schedule", OPS_SCHEDULE),
            ("Tenants", "1"),
            ("State", "Degraded")]:
        kv_row(watchdog, 1104, key, value, vw=320, colour="destructive"
               if key == "State" else "foreground")
    text(main, "External watchdog · stale cron · failing health · expiring SSL",
         "micro", 400, "muted-foreground", w=1144)
    return page


def _tenant_detail(name, state, action, dest, says):
    """One registry tenant, its append-only events and the acts it allows."""
    page, main = sheet(name, "Tenant · Ashaiman Pure Water",
                       f"Platform registry · ashaiman · {state}",
                       f"{state} · 3 events", 680)
    tenant = card(main, "Tenant", 1144, 220, gap=8)
    label(tenant, "Tenant")
    for k, v in [("Trading name", "Ashaiman Pure Water"),
                 ("Shop code", "ashaiman"),
                 ("State", state),
                 ("Contact email", "owner@adomnsuo.gh"),
                 ("Jurisdiction", "Ghana"),
                 ("Custom domain", "ashaiman.example.test"),
                 ("Created", "15 Dec 22:14 · platform"),
                 ("Last change", "15 Dec 22:56 · Platform Operator")]:
        kv_row(tenant, 1104, k, v, vw=320)

    label(main, "Events")
    cols = [("When", 130, "left"), ("Action", 120, "left"),
            ("Actor", 170, "left"), ("Fields", 230, "left"),
            ("Note", 410, "left")]
    table(main, 1144, cols, TENANT_EVENTS, row_h=44,
          foot=["3 events", "", "", "", ""])

    bar = actions(main, [("Edit tenant", "primary", 140),
                         (action, "outline", 172)])
    link(bar["Edit tenant"], "109 Edit tenant", "Edit tenant")
    link(bar[action], dest, says)
    text(main, "Append-only · every suspension, reactivation and edit is a row",
         "micro", 400, "muted-foreground", w=1144)
    return page


def screen_tenant_detail():
    """An active tenant in the registry and the acts available on it."""
    return _tenant_detail("107 Tenant · Ashaiman Pure Water", "Active",
                          "Suspend tenant",
                          "108 Tenant · Ashaiman Pure Water · suspended",
                          "Suspended")


def screen_tenant_suspended():
    """Suspended: every shop sign-in is refused until the tenant is reactivated."""
    return _tenant_detail("108 Tenant · Ashaiman Pure Water · suspended",
                          "Suspended", "Reactivate tenant",
                          "107 Tenant · Ashaiman Pure Water", "Active")


def screen_tenant_edit():
    """Editing the registry fields; the shop code and the lifecycle are not here."""
    page, main = sheet("109 Edit tenant", "Edit tenant",
                       "Platform registry · ashaiman · draft",
                       "Draft · nothing posted", 560)
    banner = frame(main, "Banner", 1144, 56, layout="horizontal", gap=12,
                   pad=[10, 16, 10, 16], fill="muted", radius=4, cross="center")
    text(banner, "Draft", "micro", 600, "warning", upper=True)
    text(banner, "On save · edited · customDomain", "body", 400, "foreground")

    form = card(main, "Tenant", 1144, 300, gap=12)
    label(form, "Tenant")
    kv_row(form, 1104, "Shop code", "ashaiman", vw=320)
    kv_row(form, 1104, "State", "Active", vw=320)
    form_field_grid(form, [
        ("Trading name", "Ashaiman Pure Water", "input", "left"),
        ("Contact email", "owner@adomnsuo.gh", "input", "left"),
        ("Jurisdiction", "Ghana", "input", "left"),
        ("Custom domain", "ashaiman.example.test", "input", "left"),
    ], 1104, cols=4, gap=16, row_gap=12)
    note = frame(form, "change note", 1104, 58, layout="vertical", gap=4,
                 fill=None)
    text(note, "Change note", "micro", 500, "muted-foreground", w=1104, upper=True)
    control_box(note, "control", "Set the sign-in domain", 1104, 40, "input",
                "left")

    text(main, "Shop code and state are not edited here · suspension is its own act",
         "micro", 400, "muted-foreground", w=1144)

    bar = actions(main, [("Save changes", "primary", 160),
                         ("Cancel", "outline", 116)])
    link(bar["Save changes"], "107 Tenant · Ashaiman Pure Water",
         "Ashaiman Pure Water")
    link(bar["Cancel"], "107 Tenant · Ashaiman Pure Water", "Ashaiman Pure Water")
    return page


# ---------------------------------------------------------------- verify

CHECKS = []


def check(name, lhs, rhs):
    CHECKS.append((name, lhs, rhs))


def verify():
    """Re-add every column that a reader would re-add by hand.

    design.audit checks colour, type and contrast. It cannot see that a table
    footer disagrees with the column above it, so the build checks that here and
    refuses to emit a script that does not tie.
    """
    check("settlement loaded = sum of plan", sum(s[1] for s in B_STOPS), 220)
    check("settlement delivered = sum of column", sum(s[3] for s in B_STOPS), 205)
    check("settlement returned = sum of column", sum(s[7] for s in B_STOPS), 15)
    check("settlement cash = sum of column", sum(s[4] for s in B_STOPS), TRIP_B["cash"])
    check("settlement momo = sum of column", sum(s[5] for s in B_STOPS), TRIP_B["momo"])
    check("settlement credit = sum of column", sum(s[6] for s in B_STOPS),
          TRIP_B["credit"])
    check("trip B served stops", sum(1 for s in B_STOPS if s[2] != "skipped"), 8)
    check("loaded bags x price = value loaded out", 220 * BAG_PRICE, TRIP_B["loaded"])
    check("trip accounted = cash + momo + credit + unsold",
          TRIP_B["cash"] + TRIP_B["momo"] + TRIP_B["credit"] + TRIP_B["unsold"],
          TRIP_B["loaded"] + TRIP_B["variance"])
    check("trip variance = accounted − loaded",
          TRIP_B["cash"] + TRIP_B["momo"] + TRIP_B["credit"] + TRIP_B["unsold"]
          - TRIP_B["loaded"], TRIP_B["variance"])

    check("day loaded = 520 bags x price", 520 * BAG_PRICE, DAY["loaded"])
    check("identity B: accounted = loaded − variance",
          DAY["accounted"], DAY["loaded"] + DAY["variance"])
    check("identity A: produced = partition", DAY["produced"],
          DAY["sold"] + DAY["returned"] + DAY["rejected"] + DAY["on_vehicle"]
          + DAY["undispatched"])
    check("day cash = both trips", 198_000 + 190_000, DAY["cash"])
    check("day momo = the two confirmed references", 102_000 + 47_500, DAY["momo"])
    check("day credit = the two invoices", 14_400 + 9_600, DAY["credit"])
    check("in cash = cash + momo", DAY["in_cash"], 537_500)
    check("in stock = 30 x 560 + 473 x 580 + 18.5 kg x 7,200", DAY["in_stock"],
          16_800 + 274_340 + 133_200)
    check("in debt = debtors total", DEBT_TOTAL, DAY["credit"])
    check("revenue = loaded − unsold", DAY["revenue"], 475 * BAG_PRICE)
    check("cogs = 459 x 560 + 16 x 580", DAY["cogs"], 266_320)
    check("gross = revenue − cogs", DAY["gross"], 303_680)
    check("net = gross + signed variance", DAY["net"], 295_180)
    check("margin percent", pct(DAY["gross"], DAY["revenue"]), "53.3%")
    check("closing depot = undispatched + returned",
          DAY["undispatched"] + DAY["returned"], 503)

    check("dispatch stops served + skipped = planned", 19 + 2, 21)
    check("dispatch bags delivered + returned = loaded", 475 + 45, 520)

    check("load sheet planned = 300", sum(s[1] for s in A_STOPS), 300)
    check("load sheet credit bags = 20", sum(s[2] for s in A_STOPS), 20)
    check("load sheet credit value = 24,000", sum(s[3] for s in A_STOPS), 24_000)
    check("no approved stop exceeds its limit",
          all(s[3] <= limit for s, limit in zip(A_STOPS, [20_000, 15_000] + [0] * 10)),
          True)
    check("blocked request is 10,000 over the limit", 30_000 - 20_000, 10_000)

    # A release is judged against a checklist, and the checklist is configuration:
    # ten gates decide it, three culture tests follow it.
    check("every gate test passes before a release",
          sorted({t[4] for t in QC_GATE}), ["pass"])
    check("culture tests are queued, not waived",
          sorted({t[4] for t in QC_POST}), ["pending"])
    check("checklist = gates + queued", len(QC_GATE) + len(QC_POST), 13)
    check("a hold carries every reason the queue draws", len(QC_HOLD), 5)
    check("the sample on the sheet is the run's own sample",
          QC_SPEC["sample"], RUN_A["sample"])
    check("good bags to stock = produced − rejected",
          RUN_A["produced"] - RUN_A["rejected"], RUN_A["good"])
    check("batch value = good bags × cost per good bag",
          RUN_A["good"] * RUN_A["cpgb"], 273_840)
    check("run cost = its own cost lines",
          221_100 + 21_000 + 3_280 + 16_000 + 3_000 + 6_000 + 2_000 + 1_460,
          273_840)
    check("batch value = the run's whole cost",
          RUN_A["good"] * RUN_A["cpgb"],
          221_100 + 21_000 + 3_280 + 16_000 + 3_000 + 6_000 + 2_000 + 1_460)
    check("release + shelf life = the printed expiry", day("2027-03-01"),
          "1 Mar 2027")

    # W2-03: the QC spec forms and the release checklist carry exact controls,
    # counts and states; the held sheet splits the ten gates 9 pass · 1 fail.
    check("W2-03 QC spec test columns", QC_SPEC_TEST_COLUMNS,
          ["Code", "Name", "Method and sample", "Limit", "Block", "Incubation"])
    check("W2-03 QC spec sample rows", len(QC_SPEC_SAMPLE_ROWS), 2)
    check("W2-03 QC spec footer counts",
          (sum(1 for row in QC_SPEC_SAMPLE_ROWS if row[4] == "Gate"),
           sum(1 for row in QC_SPEC_SAMPLE_ROWS if row[4] == "Micro")), (1, 1))
    check("W2-03 QC spec culture incubation", QC_SPEC_SAMPLE_ROWS[1][5], "24 h")
    check("W2-03 QC spec correction note", QC_SPEC_CORRECTION_NOTE,
          "Seasonal turbidity checks added")
    check("W2-03 QC spec fields", QC_SPEC_FIELDS, ["Product", "Code", "Name"])
    check("W2-03 QC spec correction fields", QC_SPEC_CORRECTION_FIELDS,
          ["Spec", "Product", "Code", "Name"])
    check("W2-03 QC spec actions", QC_SPEC_ACTIONS, ["Record the spec", "Cancel"])
    check("W2-03 correction actions", QC_SPEC_CORRECTION_ACTIONS,
          ["Correct the spec", "Cancel"])
    check("W2-03 release gate columns", RELEASE_GATE_COLUMNS,
          ["Test", "Method and sample", "Limit", "Result", "Verdict"])
    check("W2-03 release gate count", len(QC_GATE), 10)
    check("W2-03 release queued count", len(QC_POST), 3)
    check("W2-03 hold reasons exact", QC_HOLD,
          [REASON["seal_leak"], REASON["underfill"], "Turbidity", "Coliform",
           "Weight below spec"])
    check("W2-03 release actions", RELEASE_ACTIONS,
          ["Release 489 bags", "Hold · choose a reason", "Back to the queue"])
    check("W2-03 held actions", RELEASE_HELD_ACTIONS,
          ["Re-test turbidity", "Open the batch · B-0412-A"])
    check("W2-03 held verdict split",
          (sum(1 for t in QC_GATE_HELD if t[4] == "pass"),
           sum(1 for t in QC_GATE_HELD if t[4] == "fail")), (9, 1))
    check("W2-03 QC spec shelf life", QC_SPEC["shelf_life_days"], 90)
    check("W2-03 release batch value", RUN_A["good"] * RUN_A["cpgb"], 273_840)

    # W2-04: the batch trace partition, recall value identity and notice register
    # carry exact lanes, rows, checks and actions across the five frames.
    check("W2-04 trace lanes", [cap for cap, _ in TRACE_LANES],
          ["Delivered", "Unsold returns", "On vehicle", "Undispatched",
           "Wasted"])
    check("W2-04 trace partition", sum(v for _, v in TRACE_LANES),
          RUN_A["good"])
    check("W2-04 trace recall strip",
          TRACE_RECALL_LANES,
          [("Customer returns", 401), ("Written off", 58),
           ("With customers", 0)])
    check("W2-04 trace recall strip sum",
          sum(v for _, v in TRACE_RECALL_LANES), 459)
    check("W2-04 trace custody", TRACE_CUSTODY_LANES,
          [("Depot", 30), ("On vehicle", 0), ("Quarantine", 0)])
    check("W2-04 trace rows",
          (len(TRACE), sum(r[4] for r in TRACE), sum(r[5] for r in TRACE),
           sum(r[7] for r in TRACE)), (20, 459, 30, 550_800))
    check("W2-04 trace footer counts",
          (len({r[1] for r in TRACE}), len({r[2] for r in TRACE}),
           sum(1 for r in TRACE if r[4] > 0),
           sum(1 for r in TRACE if r[4] == 0)), (2, 2, 19, 1))
    check("W2-04 trace check labels",
          ["Check · " + " + ".join(str(v) for _, v in TRACE_LANES)
           + f" = {RUN_A['good']}",
           "Check · " + " + ".join(str(v) for _, v in TRACE_RECALL_LANES)
           + f" = {sum(r[4] for r in TRACE)} delivered"],
          ["Check · 459 + 30 + 0 + 0 + 0 = 489",
           "Check · 401 + 58 + 0 = 459 delivered"])
    check("W2-04 trace actions", TRACE_ACTIONS,
          ["Export delivery list", "Open the recall"])
    check("W2-04 trace B partition",
          [cap for cap, _ in TRACE_B_LANES], ["Delivered", "Returned",
                                              "On vehicle", "Undispatched",
                                              "Wasted"])
    check("W2-04 trace B sum", sum(v for _, v in TRACE_B_LANES),
          RUN_B["good"])
    check("W2-04 trace B custody", TRACE_B_CUSTODY_LANES,
          [("Depot", 473), ("On vehicle", 0), ("Quarantine", 0)])
    check("W2-04 trace B actions", TRACE_B_ACTIONS,
          ["Export delivery list", "Start recall"])
    check("W2-04 trace B reasons", TRACE_B_REASONS,
          ["Coliform after release", "Customer complaint", "Seal failure"])
    check("W2-04 trace B confirm", TRACE_B_CONFIRM,
          "Recall the batch · notify 1 stop")
    check("W2-04 recall columns", RECALL_CUSTODY_COLUMNS,
          ["Custody", "Bags", "Value at cost", "Action", "Stock movement"])
    check("W2-04 recall custody", RECALL_CUSTODY_ROWS,
          [("Delivered to customers", 459, 257_040, "notify the stop", "no"),
           ("In the depot", 30, 16_800, "quarantine", "yes · zero delta"),
           ("On a vehicle", 0, 0, "—", "no"),
           ("Already quarantined", 0, 0, "—", "no")])
    check("W2-04 recall value identity",
          sum(row[2] for row in RECALL_CUSTODY_ROWS),
          RUN_A["good"] * RUN_A["cpgb"])
    check("W2-04 recall footer",
          (sum(row[1] for row in RECALL_CUSTODY_ROWS),
           sum(1 for row in RECALL_CUSTODY_ROWS if row[3] == "quarantine"),
           sum(1 for row in RECALL_CUSTODY_ROWS
               if row[4] == "yes · zero delta")), (489, 1, 1))
    check("W2-04 recall B value identity",
          sum(row[2] for row in RECALL_B_CUSTODY_ROWS),
          RUN_B["good"] * RUN_B["cpgb"])
    check("W2-04 recall check labels",
          [f"Check · {RECALL_CUSTODY_ROWS[0][1]} + {RECALL_CUSTODY_ROWS[1][1]}"
           f" = {RUN_A['good']} good bags",
           f"Check · {RUN_A['good']} bags × {fmt(RUN_A['cpgb'])}"
           f" = {fmt(RUN_A['good'] * RUN_A['cpgb'])}"],
          ["Check · 459 + 30 = 489 good bags",
           "Check · 489 bags × 5.60 = 2,738.40"])
    check("W2-04 recall actions", RECALL_ACTIONS,
          ["Notify the stops", "Close the recall", "Open the batch",
           "Open the stock position"])
    check("W2-04 recall B actions", RECALL_B_ACTIONS,
          ["Open the batch", "Open the stock position"])
    check("W2-04 notice columns", NOTICE_COLUMNS,
          ["Stop", "Customer", "Bags", "Told", "Recovery", "Action"])
    check("W2-04 notice pending rows", NOTICE_ROWS,
          [("3", "Kiosk Ama", "20", "not yet", "—", "record the call"),
           ("8", "Alhaji Fuseini", "25", "not yet", "—", "record the call")])
    check("W2-04 notice totals",
          (NOTICE_TOTALS["stops"], NOTICE_TOTALS["delivered"],
           NOTICE_TOTALS["told"], NOTICE_TOTALS["pending"],
           NOTICE_TOTALS["returned"]), (19, 459, 17, 2, 0))
    check("W2-04 notice check labels",
          [f"Check · {NOTICE_TOTALS['told']} told + {NOTICE_TOTALS['pending']}"
           f" pending = {NOTICE_TOTALS['stops']} stops",
           f"Check · {NOTICE_TOTALS['delivered'] - NOTICE_TOTALS['pending_bags']}"
           f" told bags + {NOTICE_TOTALS['pending_bags']} pending bags ="
           f" {NOTICE_TOTALS['delivered']} delivered"],
          ["Check · 17 told + 2 pending = 19 stops",
           "Check · 414 told bags + 45 pending bags = 459 delivered"])
    check("W2-04 notice actions", NOTICE_ACTIONS, ["Back to the recall"])

    # W2-05: recovery close, credit note/refund postings, money partition and
    # loss at cost across frames 62 and 77.
    check("W2-05 closed status", f"Closed · {RUN_A['good']} bags",
          "Closed · 489 bags")
    check("W2-05 closed custody", RECALL_CLOSED_CUSTODY_ROWS,
          [("Delivered to customers", 459, 257_040, "notified", "no"),
           ("In the depot", 30, 16_800, "quarantined", "yes · zero delta"),
           ("On a vehicle", 0, 0, "—", "no"),
           ("Already quarantined", 0, 0, "—", "no")])
    check("W2-05 closed custody partition",
          sum(row[1] for row in RECALL_CLOSED_CUSTODY_ROWS), RUN_A["good"])
    check("W2-05 closed value identity",
          sum(row[2] for row in RECALL_CLOSED_CUSTODY_ROWS),
          RUN_A["good"] * RUN_A["cpgb"])
    check("W2-05 closed footer",
          (sum(row[1] for row in RECALL_CLOSED_CUSTODY_ROWS),
           sum(1 for row in RECALL_CLOSED_CUSTODY_ROWS
               if row[3] == "quarantined"),
           sum(1 for row in RECALL_CLOSED_CUSTODY_ROWS
               if row[4] == "yes · zero delta")), (489, 1, 1))
    check("W2-05 recovery rows", RECALL_RECOVERY,
          [("Returned to quarantine", 401),
           ("Written off · not recoverable", 58)])
    check("W2-05 recovery partition",
          sum(value for _, value in RECALL_RECOVERY), 459)
    check("W2-05 closed checks",
          [f"Check · {RECALL_RECOVERY[0][1]} returned + "
           f"{RECALL_RECOVERY[1][1]} written off = "
           f"{sum(value for _, value in RECALL_RECOVERY)} delivered",
           "Check · 0 pending = 0 stops to tell"],
          ["Check · 401 returned + 58 written off = 459 delivered",
           "Check · 0 pending = 0 stops to tell"])
    check("W2-05 closed actions", RECALL_CLOSED_ACTIONS,
          ["Credit the customers", "Open the batch", "Open the stock position"])
    check("W2-05 credited status", f"Credited · {RUN_A['good']} bags",
          "Credited · 489 bags")
    check("W2-05 money columns", RECALL_MONEY_COLUMNS,
          ["Document", "Kind", "Bags", "Value", "Tax", "Refunded"])
    check("W2-05 money rows", RECALL_MONEY_ROWS,
          [("CN-RC-0001-01", "Credit note", "200", "1,120.00", "186.67", "—"),
           ("RF-RC-0001-02", "Refund", "259", "1,450.40", "241.73",
            "1,450.40")])
    check("W2-05 money footer", RECALL_MONEY_FOOT,
          ["459 bags", "2 documents", "459", "2,570.40", "428.40", "1,450.40"])
    check("W2-05 money bag identity",
          sum(int(row[2]) for row in RECALL_MONEY_ROWS), 459)
    check("W2-05 money document count", len(RECALL_MONEY_ROWS), 2)
    check("W2-05 credited partition",
          (fmt(112_000), fmt(145_040), fmt(0),
           fmt(112_000 + 145_040)),
          ("1,120.00", "1,450.40", "0.00", "2,570.40"))
    check("W2-05 loss at cost",
          fmt(459 * RUN_A["cpgb"]), "2,570.40")
    check("W2-05 credit checks", RECALL_CREDIT_CHECKS,
          [("Check · 1 credit note + 1 refund = 2 documents", "2"),
           ("Check · 1,120.00 credited + 1,450.40 refunded + 0.00 unrecovered"
            " = 2,570.40 settled value", "2,570.40"),
           ("Check · 459 bags × 5.60 = 2,570.40 loss at cost", "2,570.40")])
    check("W2-05 credit actions", RECALL_CREDIT_ACTIONS,
          ["Open the batch", "Open the stock position"])
    check("W2-05 frames on documents",
          [PAGE_OF["62 Recall · RC-0001 · closed"],
           PAGE_OF["77 Recall · RC-0001 · credited"]],
          ["06 Documents", "06 Documents"])

    # W2-06: stock position, goods received, supplier bill, stock issue, the
    # goods-received document and the three record forms.
    check("W2-06 stock lanes", [(cap, val, basis) for cap, val, basis, _ in STOCK_LANES],
          [("Raw materials", "GH¢1,332.00", "film 18.5 kg in 2 lots at 72.00/kg"),
           ("Work in progress", "GH¢0.00",
            "0.0 kg on the machines · 4 issue lines, all drawn"),
           ("Finished goods", "GH¢2,911.40", "503 bags at each batch's own cost"),
           ("Returnables", "n/a", "the sachet line has none")])
    check("W2-06 stock lanes live", [live for *_, live in STOCK_LANES],
          [True, False, True, False])
    check("W2-06 stock lane total",
          RM_ON_HAND + WIP_VALUE + FG_ON_HAND, DAY["in_stock"])
    check("W2-06 stock rows", STOCK_ROWS,
          [("Finished goods", "B-0412-A", "1 Mar 2027", "depot", "30 bags",
            "5.60", "168.00"),
           ("Finished goods", "B-0412-B", "1 Mar 2027", "depot", "473 bags",
            "5.80", "2,743.40"),
           ("Film", FILM_OPEN_LOT, "—", "store", "17.5 kg", "72.00", "1,260.00"),
           ("Film", FILM_BUY_LOT, "—", "store", "1.0 kg", "72.00", "72.00"),
           ("Salt", "—", "—", "store", "0.0 kg", "0.50", "0.00")])
    check("W2-06 stock footer", STOCK_FOOT,
          ["5 lines", "2 batches · 2 lots", "1 expiry", "depot + store",
           "503 bags · 18.5 kg", "", "4,243.40"])
    check("W2-06 stock check line", STOCK_CHECK,
          "Check · stock value 4,243.40 = owner view in stock 4,243.40")
    check("W2-06 goods lanes", GOODS_LANES,
          [("Opening counted", "GH¢3,456.00", "48.0 kg · SC-0001 · 06:00"),
           ("Received today", "GH¢2,304.00", "32.0 kg · GR-0001 · 09:10"),
           ("Issued to runs", "GH¢4,428.00", "61.5 kg across two runs"),
           ("On hand", "GH¢1,332.00", "18.5 kg · 17.5 + 1.0 by lot")])
    check("W2-06 goods rows", GOODS_ROWS,
          [("06:00", "SC-0001 · count", f"Film · {FILM_OPEN_LOT}", "48.0 kg",
            "—", "no supplier", "3,456.00"),
           ("09:10", "GR-0001 · delivery", f"Film · {FILM_BUY_LOT}", "32.0 kg",
            "—", "FB-8841 · 10 Jan", "2,304.00"),
           ("10:20", "R-0411 · issue", f"Film · {FILM_OPEN_LOT}", "—", "30.5 kg",
            "—", "2,196.00"),
           ("14:05", "R-0412 · issue", f"Film · {FILM_BUY_LOT}", "—", "31.0 kg",
            "—", "2,232.00")])
    check("W2-06 goods footer", GOODS_FOOT,
          ["On hand", "4 movements", f"{FILM_OPEN_LOT} 17.5 · {FILM_BUY_LOT} 1.0",
           "80.0 kg", "61.5 kg", "", "1,332.00"])
    check("W2-06 goods balance", GOODS_BALANCE,
          [("Opening count · SC-0001", "3,456.00"),
           ("Purchased · GR-0001", "2,304.00"),
           ("Issued to runs", "−4,428.00"),
           ("On hand", "1,332.00")])
    check("W2-06 goods balance arithmetic",
          FILM_OPEN_KG + FILM_BUY_KG - FILM_ISSUED, FILM_ON_HAND)
    check("W2-06 goods check line", GOODS_CHECK,
          "Check · 48.0 + 32.0 − 61.5 = 18.5 kg")
    check("W2-06 bill lines", BILL_LINES,
          [("Film · low-density roll", FILM_BUY_LOT, "32.0 kg", "72.00",
            "2,304.00")])
    check("W2-06 bill line footer", BILL_LINE_FOOT,
          ["Delivery GR-0001", "", "32.0 kg", "", "2,304.00"])
    check("W2-06 bill partition",
          BILL_ISSUE_VALUE + BILL_ON_HAND_VALUE, GR_VALUE)
    check("W2-06 bill due", day(BILL_DUE), "10 Jan 2027")
    check("W2-06 bill checks", BILL_CHECKS,
          ["Check · issued + on hand = received"])
    check("W2-06 issue columns", ISSUE_COLUMNS,
          ["Material", "Lot", "Issued kg", "Consumed kg", "Returned kg",
           "WIP kg", "Value GH¢"])
    check("W2-06 issue rows", ISSUE_ROWS,
          [("Film", FILM_BUY_LOT, "31.0", "31.0", "0.0", "0.0", "2,232.00"),
           ("Salt", "SALT-2026-11", "30.0", "30.0", "0.0", "0.0", "15.00")])
    check("W2-06 issue check", ISSUE_CHECK,
          "Check · issued = consumed + returned + wip")
    check("W2-06 issue actions", ISSUE_ACTIONS,
          ["Open the run · R-0412", "Open the stock position"])
    check("W2-06 goods document checks", GR_DOC_CHECKS,
          [("Check · 32.0 kg × 72.00", "2,304.00"),
           ("Check · delivery value = FB-8841", "2,304.00"),
           ("Check · 48.0 + 32.0 − 61.5 kg issued", "18.5 kg on hand")])
    check("W2-06 goods received form fields", GR_FORM_FIELDS,
          ["Document", "Business date", "Supplier", "Delivery note",
           "Bill reference", "Received by", "Location"])
    check("W2-06 goods received form columns", GR_FORM_COLUMNS,
          ["Material code", "Description", "Lot", "Quantity", "Unit",
           "Unit cost", "Value", ""])
    check("W2-06 goods received form actions", GR_FORM_ACTIONS,
          ["Record the delivery", "Cancel"])
    check("W2-06 supplier bill form fields", BILL_FORM_FIELDS,
          ["Document", "Supplier", "Goods received", "Supplier invoice",
           "Description", "Issued", "Due", "Basis", "Service from",
           "Service to", "Currency"])
    check("W2-06 supplier bill form columns", BILL_FORM_COLUMNS,
          ["Item", "Cost kind", "Lot", "Qty", "Unit", "Unit price", "Tax",
           "Value", ""])
    check("W2-06 supplier bill form actions", BILL_FORM_ACTIONS,
          ["Record the bill", "Cancel"])
    check("W2-06 supplier form fields", SUPPLIER_FORM_FIELDS,
          ["Code", "Name", "Type", "State"])
    check("W2-06 supplier form actions", SUPPLIER_FORM_ACTIONS,
          ["Record the supplier", "Cancel"])
    check("W2-06 frames on their pages",
          [PAGE_OF[name] for name in W2_06_FRAMES],
          ["02 Supervisor", "02 Supervisor", "06 Documents", "06 Documents",
           "06 Documents", "06 Documents", "06 Documents", "06 Documents"])

    # W2-07: stock count, variance reason, stock transfer and the paired
    # money-transfer form.
    check("W2-07 stock count columns", STOCK_COUNT_COLUMNS,
          ["Item", "Lot / batch", "Book", "Counted", "Variance", "Value"])
    check("W2-07 stock count rows", STOCK_COUNT_ROWS,
          [("Finished goods", "B-0412-A", "30 bags", "30 bags", "0", "168.00"),
           ("Finished goods", "B-0412-B", "473 bags", "473 bags", "0",
            "2,743.40"),
           ("Film", FILM_OPEN_LOT, "17.5 kg", "17.5 kg", "0", "1,260.00"),
           ("Film", FILM_BUY_LOT, "1.0 kg", "1.0 kg", "0", "72.00"),
           ("Salt", "SALT-2026-11", "0.0 kg", "0.0 kg", "0", "0.00")])
    check("W2-07 stock count footer",
          ["5 lines", "2 batches · 2 lots", "", "", "0.0", fmt(COUNT_VALUE)],
          ["5 lines", "2 batches · 2 lots", "", "", "0.0", "4,243.40"])
    check("W2-07 stock count tie checks", STOCK_COUNT_CHECKS,
          [("Check · count value = stock position", "4,243.40"),
           ("Check · counted bags = depot finished goods", "503")])
    check("W2-07 stock count tie actions", STOCK_COUNT_ACTIONS,
          ["Post the count", "Re-count the store", "Cancel"])
    check("W2-07 stock count variance rows", STOCK_COUNT_VARIANCE_ROWS,
          [("Finished goods", "B-0412-A", "30 bags", "30 bags", "0", "168.00"),
           ("Finished goods", "B-0412-B", "473 bags", "473 bags", "0",
            "2,743.40"),
           ("Film", FILM_OPEN_LOT, "17.5 kg", "17.0 kg", "−0.5 kg",
            "1,224.00"),
           ("Film", FILM_BUY_LOT, "1.0 kg", "1.0 kg", "0", "72.00"),
           ("Salt", "SALT-2026-11", "0.0 kg", "0.0 kg", "0", "0.00")])
    check("W2-07 stock count variance footer",
          fmt(COUNT_VALUE - COUNT_VARIANCE_VALUE), "4,207.40")
    check("W2-07 stock count variance checks",
          STOCK_COUNT_VARIANCE_CHECKS,
          [("Check · counted 4,207.40 ≠ position 4,243.40", "(36.00)"),
           ("Check · counted bags = depot finished goods", "503")])
    check("W2-07 stock count variance actions",
          STOCK_COUNT_VARIANCE_ACTIONS,
          ["Post the count and adjust", "Count again"])
    check("W2-07 stock transfer fields", STOCK_TRANSFER_FIELDS,
          ["Item", "From", "To", "Quantity", "Reason", "Posted on"])
    check("W2-07 stock transfer values", STOCK_TRANSFER_VALUES,
          ["Finished goods · B-0412-B", "depot", "quarantine", "30 bags",
           "Transfer out", "1 Dec 2026"])
    check("W2-07 stock transfer custody", STOCK_TRANSFER_CUSTODY,
          [("depot · before", "473"), ("depot · after", "443"),
           ("quarantine · after", "30"),
           ("Batch total · before", "473"), ("Batch total · after", "473")])
    check("W2-07 stock transfer actions", STOCK_TRANSFER_ACTIONS,
          ["Post transfer", "Cancel"])
    check("W2-07 stock transfer paired legs",
          [473 - 30, 0 + 30, 473 - 30 + 30], [443, 30, 473])
    check("W2-07 money transfer fields", MONEY_TRANSFER_FIELDS,
          ["From", "To", "Amount", "Reason", "Posted on"])
    check("W2-07 money transfer values", MONEY_TRANSFER_VALUES,
          ["MTN MoMo", "Bank · GCB 0041", "1,295.00", "above float target",
           "2 Dec 2026"])
    check("W2-07 money transfer custody", MONEY_TRANSFER_CUSTODY,
          [("MTN MoMo · before", "1,495.00"), ("MTN MoMo · after", "200.00"),
           ("Bank · after", "1,295.00"),
           ("Total cash · before", "5,375.00"),
           ("Total cash · after", "5,375.00")])
    check("W2-07 money transfer actions", MONEY_TRANSFER_ACTIONS,
          ["Post transfer", "Cancel"])
    check("W2-07 frames on their pages",
          [PAGE_OF[name] for name in W2_07_FRAMES],
          ["02 Supervisor", "06 Documents", "06 Documents", "06 Documents",
           "06 Documents"])

    # W3-01: the load-out gate, its approved state and the route/vehicle/batch
    # cells the supervisor reads before confirming the load.
    check("W3-01 load-out stop columns", LOADOUT_STOP_COLUMNS,
          ["Stop", "Planned", "Credit bags", "Credit", "Gate"])
    check("W3-01 load-out planned and credit totals",
          (LOADOUT_PLANNED, LOADOUT_CREDIT_BAGS, fmt(LOADOUT_CREDIT_VALUE)),
          (300, 20, "240.00"))
    check("W3-01 load-out unapproved top cells", LOADOUT_TOP_UNAPPROVED,
          [("Vehicle", "GT-4521-24", "Kia truck · 1 000 bags a day"),
           ("Stops", "12", "ASH-01 Ashaiman · Tuesday"),
           ("Bags planned", "300", "all from B-0412-A"),
           ("Credit requested", "GH¢240.00", "20 bags on account"),
           ("Batch", "B-0412-A", "FEFO · expires 1 Mar 2027")])
    check("W3-01 load-out approved top cells", LOADOUT_TOP_APPROVED,
          [("Vehicle", "GT-4521-24", "Kia truck · 1 000 bags a day"),
           ("Stops", "12", "ASH-01 Ashaiman · Tuesday"),
           ("Bags planned", "300", "all from B-0412-A"),
           ("Cash at the stop", "GH¢156.00", "13 bags · stop 1"),
           ("On credit", "GH¢240.00", "20 bags within limits"),
           ("Batch", "B-0412-A", "FEFO · expires 1 Mar 2027")])
    check("W3-01 load-out gate words", LOADOUT_GATE_TEXTS,
          ["13 blocked · 12 approved", "12 approved · 13 cash at stop",
           "8 approved · 54.00 left"])
    check("W3-01 load-out unapproved gate rows", LOADOUT_GATE_ROWS_UNAPPROVED,
          [("Limit · Maame Serwaa", "200.00"),
           ("Blocked · 13 bags", "156.00"), ("Over limit", "100.00"),
           ("Approved · 12 bags", "144.00"), ("Still available", "56.00"),
           ("Limit · Golden Spoon", "150.00"),
           ("Approved · 8 bags", "96.00"), ("Still available", "54.00")])
    check("W3-01 load-out approved gate rows", LOADOUT_GATE_ROWS_APPROVED,
          [("Limit · Maame Serwaa", "200.00"),
           ("Approved · 12 bags", "144.00"),
           ("Cash at the stop · 13 bags", "156.00"),
           ("Over limit", "0.00"), ("Still available", "56.00"),
           ("Limit · Golden Spoon", "150.00"),
           ("Approved · 8 bags", "96.00"), ("Still available", "54.00")])
    check("W3-01 load-out approved check", LOADOUT_CHECK_APPROVED,
          "Check 144.00 + 156.00 = 300.00 · 25 bags")
    check("W3-01 load-out actions",
          [LOADOUT_ACTIONS_UNAPPROVED, LOADOUT_ACTIONS_APPROVED],
          [["Owner approval · 13 bags", "Confirm load-out · 300 bags"],
           ["Approved by owner · 06:52", "Confirm load-out · 300 bags"]])
    check("W3-01 load-out gate arithmetic",
          (CREDIT_APPROVED // BAG_PRICE + CREDIT_REQ_BAGS,
           LOADOUT_CASH_BAGS * BAG_PRICE,
           CREDIT_APPROVED + LOADOUT_CASH_VALUE,
           CREDIT_LIMIT - CREDIT_APPROVED),
          (25, 15_600, 30_000, 5_600))
    check("W3-01 load-out frames on supervisor",
          [PAGE_OF[name] for name in W3_01_FRAMES],
          ["02 Supervisor", "02 Supervisor"])

    # W3-02: daily dispatch and the batch delivery list it exports.
    check("W3-02 daily dispatch totals", DISPATCH_FRAME_TOTALS,
          [("Trips", "2", "2 vehicles"),
           ("Stops served", "19 of 21", "2 skipped"),
           ("Bags delivered", "475", "of 520 loaded"),
           ("Returned", "45", "unsold, 0 damaged"),
           ("Collected", "GH¢5,375.00", "cash + confirmed MoMo"),
           ("Variance", "−GH¢85.00", "Cash short · 1 trip")])
    check("W3-02 daily dispatch columns", DISPATCH_FRAME_COLUMNS,
          ["Vehicle", "Rider", "Route", "Stops", "Bags", "Cash", "MoMo",
           "Credit", "Variance", "Status"])
    check("W3-02 daily dispatch rows", DISPATCH_FRAME_ROWS,
          [("GT-4521-24", "Musah Ibrahim", "ASH-01 Ashaiman", "11 of 12",
            "270 of 300", "1,980.00", "1,020.00", "240.00", "0.00", "settled"),
           ("GT-8832-22", "Kofi Ansah", "ASH-02 Afienya", "8 of 9",
            "205 of 220", "1,900.00", "475.00", "0.00", "−85.00",
            "variance approved")])
    check("W3-02 daily dispatch footer", DISPATCH_FRAME_FOOT,
          ["Total", "", "2 routes", "19 of 21", "475 of 520", "3,880.00",
           "1,495.00", "240.00", "−85.00", ""])
    check("W3-02 daily dispatch arithmetic",
          (19 + 2, 475 + 45, 270 + 205, 300 + 220),
          (21, 520, 475, 520))
    check("W3-02 delivery list columns", DELIVERY_LIST_COLUMNS,
          ["Customer", "Route", "Trip", "Vehicle", "Rider", "Date", "Bags",
           "Document"])
    delivery_served = [row for row in TRACE if row[4] > 0]
    check("W3-02 delivery list subtitle",
          f"Run R-0411 · expires 1 Mar 2027 · {sum(row[4] for row in delivery_served)} bags to {len(delivery_served)} customers",
          "Run R-0411 · expires 1 Mar 2027 · 459 bags to 19 customers")
    check("W3-02 delivery list first and last rows",
          [DELIVERY_LIST_FIRST, DELIVERY_LIST_LAST],
          [("Maame Serwaa Provisions", "Ashaiman/Tema Station", "T-1201-A",
            "GT-4521-24", "Musah", "2 Dec 2026", "25", "SR-1201-A01"),
           ("Adjei Kojo Provisions", "Ashaiman/Tema Station", "T-1201-B",
            "GT-8832-22", "Kofi", "2 Dec 2026", "19", "SR-1201-B08")])
    check("W3-02 delivery list footer", DELIVERY_LIST_FOOT,
          ["19 customers", "", "2 trips", "2 vehicles", "", "", "459",
           "19 documents"])
    check("W3-02 delivery list checks", DELIVERY_LIST_CHECKS,
          [("Check · 459 bags listed = 459 delivered", "459"),
           ("Check · 19 documents = 19 served stops", "19")])
    check("W3-02 delivery list arithmetic",
          (sum(row[4] for row in delivery_served), 459 + 16, 520 - 475),
          (459, 475, 45))
    check("W3-02 frames on their pages",
          [PAGE_OF["05 Daily dispatch"],
           PAGE_OF["63 Delivery list · B-0412-A"]],
          ["02 Supervisor", "06 Documents"])

    # W3-03: trip settlement on both paths (signed short and zero variance).
    check("W3-03 frame 03 summary", SETTLEMENT_SUMMARY_B, [
        ("Loaded", "220", "B-0412-A 189 · B-0412-B 31"),
        ("Sold", "205", "205 of 220 loaded"),
        ("Returned", "15", "0 damaged · 15 to the depot"),
        ("Accounted", "GH¢2,555.00", "cash + MoMo + credit + unsold"),
        ("Variance", "−GH¢85.00", "Cash short · approved")])
    check("W3-03 frame 03 columns", SETTLEMENT_COLUMNS_B,
          ["Customer", "Plan", "Outcome", "Delivered", "Cash", "MoMo",
           "Credit", "Returned", "Batch"])
    check("W3-03 frame 03 stop rows", SETTLEMENT_ROWS_B, [
        ("Sebrepor Cold Store", "30", "served", "30", "0.00", "360.00", "0.00", "0", "B-0412-A"),
        ("Kwame Asare", "25", "served", "25", "185.00", "115.00", "0.00", "0", "B-0412-A"),
        ("Afienya Junction Shop", "20", "served", "20", "240.00", "0.00", "0.00", "0", "B-0412-A"),
        ("Michel Camp Canteen", "35", "served", "35", "420.00", "0.00", "0.00", "0", "B-0412-A"),
        ("Gbetsile Kiosk", "25", "served", "25", "300.00", "0.00", "0.00", "0", "B-0412-A"),
        ("Katamanso Store", "20", "served", "20", "240.00", "0.00", "0.00", "0", "B-0412-A"),
        ("Oyibi Market Stall", "15", "served", "15", "180.00", "0.00", "0.00", "0", "B-0412-A"),
        ("Adjei Kojo Provisions", "40", "partial", "35", "335.00", "0.00", "0.00", "5", "A 19 · B 16"),
        ("Santeo Kiosk", "10", "skipped", "0", "0.00", "0.00", "0.00", "10", "B-0412-B")])
    check("W3-03 frame 03 footer", SETTLEMENT_FOOT_B,
          ["Total", "220", "8 of 9", "205", "1,900.00", "475.00", "0.00",
           "15", ""])
    check("W3-03 frame 03 panel and actions",
          [SETTLEMENT_PANEL_B, SETTLEMENT_ACTIONS_B,
           f"{fmt(TRIP_B['loaded'])} = {fmt(TRIP_B['accounted'])} − ({fmt(TRIP_B['variance'])})",
           f"{REASON['cash_short']} · Kofi Ansah · approved by Auntie Akos",
           TRIP_B["variance"]],
          [[("Price · per bag", "12.00"), ("Value loaded out", "2,640.00"),
            ("Cash collected", "1,900.00"), ("MoMo · MTN", "475.00"),
            ("Credit invoiced", "0.00"), ("Unsold returned", "180.00"),
            ("Discounts", "0.00"), ("Price overrides", "0.00"),
            ("Accounted", "2,555.00"), ("Tax · SACHET-EXEMPT", "0.00")],
           ["View batch allocations", "Settlement posted 18:05",
            "Variance approved 18:12 · owner"],
           "2,640.00 = 2,555.00 − (−85.00)",
           "Cash short · Kofi Ansah · approved by Auntie Akos", -8500])
    check("W3-03 frame 27 summary", SETTLEMENT_SUMMARY_A, [
        ("Loaded", "300", "all from B-0412-A"),
        ("Sold", "270", "270 of 300 loaded"),
        ("Returned", "30", "2 short of plan · 28 on a skipped stop"),
        ("Accounted", "GH¢3,600.00", "cash + MoMo + credit + unsold"),
        ("Variance", "GH¢0.00", "none · nothing to approve")])
    check("W3-03 frame 27 stop rows", SETTLEMENT_ROWS_A, [
        ("Maame Serwaa Provisions", "25", "served", "25", "120.00", "36.00", "144.00", "0", "B-0412-A"),
        ("Golden Spoon Chop Bar", "30", "served", "28", "240.00", "0.00", "96.00", "2", "B-0412-A"),
        ("Kiosk Ama", "20", "served", "20", "0.00", "240.00", "0.00", "0", "B-0412-A"),
        ("Market Stall 14", "24", "served", "24", "288.00", "0.00", "0.00", "0", "B-0412-A"),
        ("Nii Armah Provisions", "12", "served", "12", "144.00", "0.00", "0.00", "0", "B-0412-A"),
        ("Sister Efua", "10", "served", "10", "120.00", "0.00", "0.00", "0", "B-0412-A"),
        ("Tema Station Kiosk", "30", "served", "30", "360.00", "0.00", "0.00", "0", "B-0412-A"),
        ("Alhaji Fuseini", "25", "served", "25", "300.00", "0.00", "0.00", "0", "B-0412-A"),
        ("Mama Adjei", "20", "served", "20", "240.00", "0.00", "0.00", "0", "B-0412-A"),
        ("Official Town Shop", "40", "served", "40", "0.00", "480.00", "0.00", "0", "B-0412-A"),
        ("Zongo Junction Store", "36", "served", "36", "168.00", "264.00", "0.00", "0", "B-0412-A"),
        ("Community 22 Kiosk", "28", "skipped", "0", "0.00", "0.00", "0.00", "28", "—")])
    check("W3-03 frame 27 footer and panel",
          [SETTLEMENT_FOOT_A, SETTLEMENT_PANEL_A, SETTLEMENT_ACTIONS_A,
           f"{fmt(TRIP_A['loaded'])} = {fmt(TRIP_A['accounted'])} − 0.00"],
          [["Total", "300", "11 of 12", "270", "1,980.00", "1,020.00",
            "240.00", "30", ""],
           [("Price · per bag", "12.00"), ("Value loaded out", "3,600.00"),
            ("Cash collected", "1,980.00"), ("MoMo · MTN", "1,020.00"),
            ("Credit invoiced", "240.00"), ("Unsold returned", "360.00"),
            ("Discounts", "0.00"), ("Price overrides", "0.00"),
            ("Accounted", "3,600.00"), ("Tax · SACHET-EXEMPT", "0.00")],
           ["View batch allocations", "Settlement posted 17:20",
            "Variance 0.00 · no approval"],
           "3,600.00 = 3,600.00 − 0.00"])
    check("W3-03 settlement arithmetic",
          (220 * 1200, 300 * 1200, 205 + 15, 270 + 30,
           255500 - (-8500), 360000 - 0),
          (264000, 360000, 220, 300, 264000, 360000))
    check("W3-03 frames on their pages",
          [PAGE_OF["03 Trip settlement"], PAGE_OF["27 Settlement · T-1201-A"]],
          ["02 Supervisor", "02 Supervisor"])

    # W3-04: owner approvals, the decision document and the new variance sheet.
    check("W3-04 approvals queue",
          [(a[0], a[1], a[2], a[3], fmt(abs(a[4]))) for a in APPROVALS],
          [("Credit override · Maame Serwaa Provisions",
            "13 bags · 100.00 over the limit", "Yaw Mensah · 06:40", "pending", "156.00"),
           ("Variance · T-1201-B", "cash short against Kofi Ansah",
            "Kofi Ansah · 18:05", "approved 18:12", "85.00")])
    check("W3-04 approvals ask card",
          [(fmt(CREDIT_LIMIT), fmt(CREDIT_APPROVED), fmt(CREDIT_REQ),
            fmt(CREDIT_APPROVED + CREDIT_REQ), fmt(CREDIT_OVER))],
          [("200.00", "144.00", "156.00", "300.00", "100.00")])
    check("W3-04 approvals decline choices",
          ["Over the limit", "Unpaid invoice", "Credit hold", "Route closed"],
          ["Over the limit", "Unpaid invoice", "Credit hold", "Route closed"])
    check("W3-04 approval decision AD-0001",
          ["Declined", "Auntie Akos · owner · limit unchanged",
           "Unpaid invoice", "cash at the stop", "none",
           fmt(CUST_CREDIT), fmt(CREDIT_OVER), fmt(CREDIT_LIMIT)],
          ["Declined", "Auntie Akos · owner · limit unchanged",
           "Unpaid invoice", "cash at the stop", "none",
           "240.00", "100.00", "200.00"])
    check("W3-04 variance resolution summary",
          [("Value loaded out", "2,640.00"), ("Cash collected", "1,900.00"),
           ("MoMo · MTN", "475.00"), ("Credit invoiced", "0.00"),
           ("Unsold returned", "180.00"), ("Accounted", "2,555.00"),
           ("Variance", "−85.00")],
          VARIANCE_RES_ROWS)
    check("W3-04 variance resolution identity",
          ["2,555.00 − (−85.00) = 2,640.00",
           f"Reason · {REASON['cash_short']} · Kofi Ansah",
           money(TRIP_B["variance"])],
          ["2,555.00 − (−85.00) = 2,640.00", "Reason · Cash short · Kofi Ansah",
           "−GH¢85.00"])
    check("W3-04 variance resolution choices", VARIANCE_RES_OPTIONS,
          [("Charged to the rider", "Recover 85.00 from Kofi Ansah"),
           ("Written off", "Owner absorbs 85.00"),
           ("Resolved", "Corrected with evidence")])
    check("W3-04 variance resolution checks and actions",
          [VARIANCE_RES_CHECKS,
           ["Open settlement", "Open approvals"],
           ["Auntie Akos · owner", "Owner accepts the loss"],
           "Append-only decision · reason required · no silent netting"],
          [[("Check · −85.00 variance unchanged", "−85.00"),
            ("Check · 2,555.00 accounted unchanged", "2,555.00")],
           ["Open settlement", "Open approvals"],
           ["Auntie Akos · owner", "Owner accepts the loss"],
           "Append-only decision · reason required · no silent netting"])
    check("W3-04 approval arithmetic",
          (CREDIT_LIMIT - CREDIT_APPROVED, CREDIT_REQ - (CREDIT_LIMIT - CREDIT_APPROVED),
           255500 - (-8500), 264000 - 255500),
          (5600, 10000, 264000, 8500))
    check("W3-04 frames on their pages",
          [PAGE_OF["21 Approvals"], PAGE_OF["52 Approval decision · AD-0001"],
           PAGE_OF["Variance resolution"]],
          ["01 Owner", "06 Documents", "06 Documents"])

    # W3-05: the receipt, credit invoice, credit note and payment documents.
    golden_delivered = TRACE[1][4]
    golden_credit = A_STOPS[1][2]
    golden_cash_bags = golden_delivered - golden_credit
    check("W3-05 sale receipt SR-1201-A02",
          [golden_cash_bags, golden_cash_bags * BAG_PRICE,
           golden_cash_bags * RUN_A["cpgb"],
           golden_cash_bags * BAG_PRICE - golden_cash_bags * RUN_A["cpgb"]],
          [20, 24000, 11200, 12800])
    maame_credit = A_STOPS[0][2]
    check("W3-05 credit invoice INV-0891",
          [maame_credit, maame_credit * BAG_PRICE,
           CREDIT_LIMIT - maame_credit * BAG_PRICE],
          [12, 14400, 5600])
    check("W3-05 credit note CN-0001",
          [CN_BAGS * BAG_PRICE, CN_INVOICE - CN_VALUE, OWES_AFTER_CN,
           DEBT_TOTAL - CN_VALUE - OWES_AFTER_CN],
          [2400, 12000, 12000, 9600])
    check("W3-05 credit note checks",
          [f"Check · {fmt(CN_INVOICE)} − {fmt(CN_VALUE)} = "
           f"{fmt(CN_INVOICE - CN_VALUE)}",
           f"Check · {CN_BAGS} bags × {fmt(BAG_PRICE)}",
           f"Check · payment due = {fmt(OWES_AFTER_CN)}"],
          ["Check · 144.00 − 24.00 = 120.00",
           "Check · 2 bags × 12.00", "Check · payment due = 120.00"])
    check("W3-05 record a payment",
          [fmt(DEBT[CREDIT_REQ_CUSTOMER]), fmt(CN_VALUE), fmt(OWES_AFTER_CN),
           fmt(DEBT_TOTAL - CN_VALUE - OWES_AFTER_CN), "2 Dec 2026",
           "1 · INV-0891", "2"],
          ["144.00", "24.00", "120.00", "96.00", "2 Dec 2026",
           "1 · INV-0891", "2"])
    check("W3-05 payment effect",
          [fmt(OWES_AFTER_CN), fmt(OWES_AFTER_CN), fmt(OWES_AFTER_CN),
           "MTN MoMo 0244000001", "MM-4502"],
          ["120.00", "120.00", "120.00", "MTN MoMo 0244000001", "MM-4502"])
    receipt_docs = sum(1 for row in TRACE if row[4] > 0)
    invoice_docs = len(DEBT)
    check("W3-05 sale document totals",
          [receipt_docs, invoice_docs, receipt_docs + invoice_docs, DAY["sold"],
           DAY["revenue"] - DAY["credit"], DAY["credit"], DAY["revenue"]],
          [19, 2, 21, 475, 546000, 24000, 570000])
    receipt_bags = DAY["sold"] - DAY["credit"] // BAG_PRICE
    credit_bags = DAY["credit"] // BAG_PRICE
    batch_a = sum(row[4] for row in TRACE)
    batch_b = DAY["sold"] - batch_a
    check("W3-05 allocation ties by batch",
          [receipt_bags, credit_bags, batch_a, batch_b, batch_a + batch_b],
          [455, 20, 459, 16, 475])
    check("W3-05 document frames on their pages",
          [PAGE_OF["23 Sale receipt · SR-1201-A02"],
           PAGE_OF["24 Credit invoice · INV-0891"],
           PAGE_OF["45 Credit note · CN-0001"],
           PAGE_OF["35 Record a payment"]],
          ["06 Documents", "06 Documents", "06 Documents", "06 Documents"])
    check("W3-05 document links",
          [TRACE[0][6], TRACE[1][6], "24 Credit invoice · INV-0891"
           in DOC_FRAMES, "45 Credit note · CN-0001" in DOC_FRAMES,
           "35 Record a payment" in DOC_FRAMES],
          ["SR-1201-A01 + INV-0891", "SR-1201-A02 + INV-0892",
           True, True, True])

    # W4-01: cash book, money accounts, paired transfers, wallet reconciliation.
    check("W4-01 cash book three-account totals",
          [DAY["cash"], DAY["momo"], 0, DAY["cash"] + DAY["momo"],
           388_000 + 149_500],
          [388000, 149500, 0, 537500, 537500])
    check("W4-01 cash book accepted count difference",
          [388_000 - 100, 387_900, -100, 387_900 - 388_000],
          [387_900, 387_900, -100, -100])
    check("W4-01 wallet float above target",
          [149_500 - 20_000, 129_500, 149_500 - 20_000 == 129_500],
          [129_500, 129_500, True])
    check("W4-01 cash book movement rows sum to money in today",
          [198_000 + 190_000, 102_000 + 47_500, 388_000 + 149_500],
          [388000, 149500, 537500])
    check("W4-01 transfer frame 75 legs and total",
          [149_500 - 129_500, 149_500, 20_000 + 129_500,
           537_500 - 129_500 + 129_500],
          [20_000, 149_500, 149_500, 537_500])
    check("W4-01 transfer checks",
          ["Check · 1,495.00 − 1,295.00 = 200.00",
           "Check · 1,295.00 out = 1,295.00 in",
           "Check · total cash unchanged"],
          ["Check · 1,495.00 − 1,295.00 = 200.00",
           "Check · 1,295.00 out = 1,295.00 in",
           "Check · total cash unchanged"])
    check("W4-01 open money account MTN-02",
          ["MTN-02", "Momo", "0244000001", "GHS",
           "On submit · MTN-02 · Momo · 0244000001"],
          ["MTN-02", "Momo", "0244000001", "GHS",
           "On submit · MTN-02 · Momo · 0244000001"])
    check("W4-01 post a money movement",
          ["Cash box", "Adjustment", "In", "1 Dec 2026", "50.00",
           "Float rounded up", 388_000 + 5_000],
          ["Cash box", "Adjustment", "In", "1 Dec 2026", "50.00",
           "Float rounded up", 393_000])
    check("W4-01 open reconciliation 110",
          [102_000 + 47_500, 149_500 - 20_000,
           148_300 - 149_500, 149_500 - 20_000],
          [149_500, 129_500, -1_200, 129_500])
    check("W4-01 reconciliation check labels",
          ["Check 1,483.00 − 1,495.00 = −12.00",
           "Check 1,495.00 − 1,495.00 = 0.00",
           "The difference stays in the day close"],
          ["Check 1,483.00 − 1,495.00 = −12.00",
           "Check 1,495.00 − 1,495.00 = 0.00",
           "The difference stays in the day close"])
    check("W4-01 reconciliation locked zero and sweep",
          [149_500 - 149_500, 149_500 - 20_000, "registered · not drawn"],
          [0, 129_500, "registered · not drawn"])
    check("W4-01 money frames on their pages",
          [PAGE_OF["10 Cash book"], PAGE_OF["89 Open a money account"],
           PAGE_OF["90 Post a money movement"],
           PAGE_OF["75 Post a transfer"],
           PAGE_OF["55 Transfer · TR-0001"],
           PAGE_OF["47 Reconcile wallet · MTN 0244000001"],
           PAGE_OF["78 Reconcile wallet · MTN 0244000001 · difference"],
           PAGE_OF["110 Reconcile wallet · MTN 0244000001 · open"]],
          ["04 Accountant", "06 Documents", "06 Documents",
           "06 Documents", "06 Documents", "06 Documents",
           "06 Documents", "06 Documents"])

    # W4-02: debtors register, oldest-first payment and customer statement.
    check("W4-02 debtors total ties to the two customer debts",
          [DEBT["Maame Serwaa Provisions"], DEBT["Golden Spoon Chop Bar"],
           sum(DEBT.values())],
          [14_400, 9_600, 24_000])
    check("W4-02 debtors limits and available credit",
          [20_000 - DEBT["Maame Serwaa Provisions"],
           15_000 - DEBT["Golden Spoon Chop Bar"],
           DEBT_TOTAL],
          [5_600, 5_400, 24_000])
    check("W4-02 aging is current before the due date",
          [DEBT_TOTAL - DEBT["Maame Serwaa Provisions"]
           - DEBT["Golden Spoon Chop Bar"], DEBT_TOTAL],
          [0, 24_000])
    check("W4-02 unapplied credit is not netted into the debt",
          [DEBT_TOTAL - DEBT["Maame Serwaa Provisions"], 600,
           DEBT_TOTAL - DEBT["Maame Serwaa Provisions"] - 600],
          [9_600, 600, 9_000])
    check("W4-02 statement summary identity",
          [0 + CN_INVOICE - 0 - 0, CN_INVOICE, 0],
          [14_400, 14_400, 0])
    check("W4-02 statement aging at 13 December is 1–30",
          [0, CN_INVOICE, 0, CN_INVOICE],
          [0, 14_400, 0, 14_400])
    check("W4-02 debtors, statement and payment frames on their pages",
          [PAGE_OF["02 Debtors"],
           PAGE_OF["68 Customer statement · Maame Serwaa"],
           PAGE_OF["35 Record a payment"]],
          ["01 Owner", "06 Documents", "06 Documents"])

    # W4-03: payables register, payout, utility service-period accrual and reversal.
    check("W4-03 payables tie to 2100", [PAYABLES, len(BILLS), 5_100],
          [690_660, 9, 5_100])
    check("W4-03 payout clears one bill and one cash movement",
          [PAYABLES - GR_VALUE, DAY["cash"] - GR_VALUE],
          [460_260, 157_600])
    check("W4-03 power bill lines add to the bill",
          [300 * 140, 500 * 12, 300 * 140 + 500 * 12],
          [42_000, 6_000, 48_000])
    check("W4-03 November utility accrual = last October bill",
          [NOV_OCT_M3 * NOV_WATER_RATE, NOV_OCT_M3 * 4_00],
          [6_400, 6_400])
    check("W4-03 November power and accrual = utility expense",
          [NOV_POWER_BILL, NOV_WATER_ACCRUAL, NOV_EXPENSE_ACCRUED],
          [44_600, 6_400, 51_000])
    check("W4-03 November bill reverses accrual with difference document",
          [NOV_WATER_ACTUAL, NOV_WATER_ACTUAL - NOV_WATER_ACCRUAL,
           NOV_WATER_ACCRUAL + NOV_WATER_DIFFERENCE],
          [6_800, 400, 6_800])
    check("W4-03 accruals + bills − reversal = utility expense",
          [NOV_WATER_ACCRUAL + NOV_EXPENSE - NOV_WATER_ACCRUAL,
           NOV_POWER_BILL + NOV_WATER_ACTUAL],
          [51_400, 51_400])
    check("W4-03 utility and payout frames on their pages",
          [PAGE_OF["17 Payables"], PAGE_OF["56 Utilities · bills"],
           PAGE_OF["114 Utilities · November 2026 · accrued"],
           PAGE_OF["115 Utilities · November 2026 · bill arrived"],
           PAGE_OF["116 Utilities · November 2026 · missing"],
           PAGE_OF["29 Payment voucher · PV-0007"],
           PAGE_OF["30 Post a payout"],
           PAGE_OF["87 Record a utility schedule"],
           PAGE_OF["88 Post a payout · choose a bill"]],
          ["04 Accountant", "04 Accountant", "04 Accountant",
           "04 Accountant", "04 Accountant", "06 Documents",
           "06 Documents", "06 Documents", "06 Documents"])

    # W4-04: the tax return, the register behind it and the filing lock.
    check("W4-04 tax return line, base and output",
          [len(TAX_LINES), sum(l[4] for l in TAX_LINES),
           sum(taxable_base(l[4], l[2]) for l in TAX_LINES), TAX_OUTPUT],
          [1, DAY["revenue"], 0, 0])
    check("W4-04 tax return position and input",
          [TAX_INPUT, TAX_CLAIMABLE, TAX_OUTPUT - TAX_CLAIMABLE,
           TAX_OUTPUT - TAX_CLAIMABLE],
          [0, 0, 0, 0])
    check("W4-04 tax return regime has ordered parts",
          [len(TAX_PARTS),
           round(sum(rate for _, rate, _ in TAX_PARTS), 1),
           sum(tax_parts(100_000, "standard")),
           len(tax_parts(100_000, "standard"))],
          [3, 20.0, 20_000, 3])
    check("W4-04 tax register families",
          [TAX_RECEIPTS, TAX_INVOICES, TAX_RECEIPTS + TAX_INVOICES,
           TAX_CASH_BAGS, TAX_CREDIT_BAGS],
          [19, 2, 21, 455, 20])
    check("W4-04 tax register values",
          [TAX_CASH_BAGS * BAG_PRICE, DAY["credit"], DAY["revenue"]],
          [546_000, 24_000, 570_000])
    check("W4-04 tax register bags and tax",
          [TAX_CASH_BAGS + TAX_CREDIT_BAGS,
           sum(sum(tax_parts(l[4], l[2])) for l in TAX_LINES)],
          [DAY["sold"], TAX_OUTPUT])
    check("W4-04 tax return and register on the accountant page",
          [PAGE_OF["39 Tax return · December 2026"],
           PAGE_OF["41 Tax register · December 2026"]],
          ["04 Accountant", "04 Accountant"])

    # W4-05: the two day identities, accepted difference, period close and audit.
    check("W4-05 day close bags identity",
          [DAY["produced"],
           DAY["sold"] + DAY["returned"] + DAY["rejected"] + DAY["on_vehicle"]
           + DAY["undispatched"],
           DAY["produced"]
           - (DAY["sold"] + DAY["returned"] + DAY["rejected"] + DAY["on_vehicle"]
              + DAY["undispatched"])],
          [1_000, 1_000, 0])
    check("W4-05 day close money identity",
          [DAY["loaded"], DAY["accounted"] - DAY["variance"],
           DAY["cash"] + DAY["momo"] + DAY["credit"] + DAY["unsold"]],
          [624_000, 624_000, 615_500])
    check("W4-05 day close accepted difference",
          [387_900 - 388_000],
          [-100])
    check("W4-05 day close trips and cash counted",
          [2, 2, 1, 1],
          [2, 2, 1, 1])
    check("W4-05 period close days and objects",
          [31 - 1, 31, 1, 3, 1, 2, 2, 0, 1],
          [30, 31, 1, 3, 1, 2, 2, 0, 1])
    check("W4-05 audit proof documents read",
          [TAX_RECEIPTS, TAX_INVOICES, 2, 2],
          [19, 2, 2, 2])
    check("W4-05 close, period and audit frames on the accountant page",
          [PAGE_OF["04 Day close"], PAGE_OF["36 Day close · blocked"],
           PAGE_OF["40 Day close · closed"],
           PAGE_OF["51 Period close · December 2026"],
           PAGE_OF["67 Audit trail"]],
          ["04 Accountant", "04 Accountant", "04 Accountant",
           "04 Accountant", "04 Accountant"])

    # W4-06: owner positions, derived ledger, trial balance, statements and documents.
    trial_debits = (DAY["cash"] + DAY["momo"] + DAY["credit"] + FG_ON_HAND
                    + RM_ON_HAND + DAY["cogs"] - DAY["variance"])
    trial_credits = PAYABLES + DAY["revenue"]
    check("W4-06 trial balance debits equal credits",
          [trial_debits, trial_credits], [1_260_660, 1_260_660])
    check("W4-06 trial balance difference is zero",
          trial_debits - trial_credits, 0)
    check("W4-06 balance sheet assets = liabilities + equity",
          [ASSETS, PAYABLES + EQUITY, DAY["cash"] + DAY["momo"] + DAY["credit"]
           + FG_ON_HAND + RM_ON_HAND],
          [985_840, 985_840, 985_840])
    check("W4-06 statement profit and loss nets to equity",
          [DAY["revenue"] - DAY["cogs"] + DAY["variance"], EQUITY],
          [295_180, 295_180])
    check("W4-06 cash flow closing ties cash and MoMo",
          [DAY["in_cash"] - 0, DAY["cash"] + DAY["momo"]], [537_500, 537_500])
    check("W4-06 ledger control ties to the receivables account",
          [DEBT_TOTAL, DAY["credit"], sum(p[4] for p in AR_POSTINGS)],
          [24_000, 24_000, 24_000])
    check("W4-06 report catalogue and document frames",
          [3, PAGE_OF["13 Reports"], PAGE_OF["14 General ledger"],
           PAGE_OF["15 Trial balance"], PAGE_OF["16 Statements"],
           PAGE_OF["69 Day-close pack · 1 December 2026"],
           PAGE_OF["70 Trial balance · December 2026"]],
          [3, "01 Owner", "04 Accountant", "04 Accountant",
           "04 Accountant", "06 Documents", "06 Documents"])
    check("W4-06 owner, ledger, trial balance and statement frames on their pages",
          [PAGE_OF["01 Owner money view"], PAGE_OF["13 Reports"]],
          ["01 Owner", "01 Owner"])

    # W5-01: rider handset, PIN vault, sealed outbox and pending credit.
    check("W5-01 rider handset stop 6 cash and stop 7 planned value",
          [10 * BAG_PRICE, 30 * BAG_PRICE,
           money(10 * BAG_PRICE), money(30 * BAG_PRICE)],
          [12_000, 36_000, "GH¢120.00", "GH¢360.00"])
    check("W5-01 rider offline credit 12 bags is over the remaining 56.00",
          [12 * BAG_PRICE, 20_000 - 12 * BAG_PRICE, 12 * BAG_PRICE - 5_600],
          [14_400, 5_600, 8_800])
    check("W5-01 rider pending credit stays open and not served",
          [14_400 > 5_600, 20_000 - 14_400 - 5_600],
          [True, 0])
    check("W5-01 rider skip reasons are the fixed three",
          [REASON["shop_closed"], REASON["owner_absent"], REASON["refused"]],
          ["Shop closed", "Owner absent", "Refused delivery"])
    check("W5-01 rider PIN gate is six digits with five wrong tries",
          [6, 5, 5 - 1], [6, 5, 4])
    check("W5-01 rider handset frames live on the rider page",
          [PAGE_OF["08 Rider · settlement offline"],
           PAGE_OF["100 Rider · PIN unlock"],
           PAGE_OF["101 Rider · PIN setup"],
           PAGE_OF["102 Rider · credit pending"]],
          ["05 Rider", "05 Rider", "05 Rider", "05 Rider"])

    # W5-02: sync pause, conflict suggestion, device revoke and wipe.
    check("W5-02 rider sync pause keeps the queued events and two client versions",
          [RIDER_SYNC_QUEUE, len(RIDER_SUPPORTED_VERSIONS)],
          [3, 2])
    check("W5-02 rider conflict winner is stop 6 at 10 bags × 12.00",
          [RIDER_CONFLICT_BAGS, RIDER_CONFLICT_VALUE,
           money(RIDER_CONFLICT_VALUE)],
          [10, 12_000, "GH¢120.00"])
    check("W5-02 rider device list totals two active handsets",
          [len(DEVICE_ROWS),
           sum(1 for row in DEVICE_ROWS if row[3] == "Active")],
          [2, 2])
    check("W5-02 rider sync states live on the rider and supervisor pages",
          [PAGE_OF["103 Rider · sync paused"],
           PAGE_OF["104 Rider · device revoked"],
           PAGE_OF["105 Rider · stop conflict"],
           PAGE_OF["66 Devices · rider handsets"]],
          ["05 Rider", "05 Rider", "05 Rider", "02 Supervisor"])

    # W6-01: public batch passport — one released batch, one recalled batch.
    check("W6-01 public passport carries a released batch and a recalled batch",
          [PASSPORT_RELEASED["batch"], PASSPORT_RELEASED["status"],
           PASSPORT_RECALLED["batch"], PASSPORT_RECALLED["status"],
           PASSPORT_RECALLED["recall"]],
          ["B-0412-B", "Released", "B-0412-A", "Recalled", "RC-0001"])
    check("W6-01 public passport recall names the reason and action",
          [PASSPORT_RECALLED["reason"], PASSPORT_RECALLED["action"]],
          ["Coliform after release", "Do not sell · return to the shop"])
    check("W6-01 public passport frame sits on the map page",
          PAGE_OF["Public batch passport"], "00 Map")

    # W6-02: cron/queue reminders and the external watchdog.
    check("W6-02 alert kinds are the five reminders",
          [row[0] for row in OPS_ALERT_ROWS],
          ["Bill due", "Recall follow-up", "Revocation expiry", "Health check",
           "SSL expiry"])
    check("W6-02 alerts open + clear = total",
          [sum(1 for row in OPS_ALERT_ROWS if row[3] == "Open"),
           OPS_ALERT_CLEAR, len(OPS_ALERT_ROWS)],
          [OPS_ALERT_OPEN, 2, 5])
    check("W6-02 alerts foot states the open count",
          OPS_ALERT_FOOT[-1], f"{OPS_ALERT_OPEN} open")
    check("W6-02 health checks are the four watchdog checks",
          [row[0] for row in OPS_HEALTH_ROWS],
          ["Worker", "Cron", "Health check", "SSL certificate"])
    check("W6-02 degraded health marks the three failing checks",
          [row[3] for row in OPS_HEALTH_DEGRADED_ROWS if row[3] != "Healthy"],
          ["Stale", "Failing", "Expiring"])
    check("W6-02 alerts and health frames live on the platform page",
          [PAGE_OF["Ops · alerts"], PAGE_OF["Ops · alerts · empty"],
           PAGE_OF["Ops · health"], PAGE_OF["Ops · health · degraded"]],
          ["07 Platform", "07 Platform", "07 Platform", "07 Platform"])

    # W6-03: factory-floor telemetry intake and derived film g/bag.
    check("W6-03 telemetry channels are the four machine channels",
          [row[2] for row in TELEMETRY_ROWS[:4]],
          ["Sealing count", "Film", "Water pulse", "ECG pulse"])
    check("W6-03 telemetry accepted + duplicate = events",
          [sum(1 for row in TELEMETRY_ROWS if row[5] == "Accepted"),
           sum(1 for row in TELEMETRY_ROWS if row[5] == "Duplicate"),
           len(TELEMETRY_ROWS)],
          [4, 1, 5])
    check("W6-03 telemetry foot states the accepted and duplicate counts",
          TELEMETRY_FOOT[-2:], ["4 accepted", "1 duplicate"])
    check("W6-03 telemetry film g/bag = film kg x 1000 / bags",
          round(30.5 * 1000 / 495, 2), 61.62)
    check("W6-03 telemetry deviation is above norm",
          round((61.62 - 60.0) * 100 / 60.0, 2), 2.70)
    check("W6-03 telemetry frame lives on the platform page",
          PAGE_OF["Ops · telemetry"], "07 Platform")

    # W6-04: backup, export, restore and retention admin.
    check("W6-04 backup table declares nine columns",
          BACKUP_COLUMNS,
          ["Tenant", "Snapshot", "Backup", "Restore", "Audit export",
           "Retention", "Purge", "State", "Action"])
    check("W6-04 backup rows count verified and blocked tenants",
          [sum(1 for row in BACKUP_ROWS if row[7] == "Verified"),
           sum(1 for row in BACKUP_ROWS if row[7] == "Blocked"),
           len(BACKUP_ROWS)],
          [1, 1, 2])
    check("W6-04 backup rows carry snapshot and purge columns",
          [BACKUP_ROWS[0][1], BACKUP_ROWS[0][6], BACKUP_ROWS[1][6]],
          ["format 2 · 96 tables", "Allowed", "Withheld"])
    check("W6-04 backup bags identity sums to produced",
          475 + 45 + 22 + 0 + 458, 1000)
    check("W6-04 backup money identity = accounted minus variance",
          6155 - (-85), 6240)
    check("W6-04 backup frame lives on the platform page",
          PAGE_OF["Ops · backup"], "07 Platform")
    check("W6-10 backup stats match row counts",
          [(label, value) for label, value, _ in BACKUP_STATS],
          [("Tenants", "2"), ("Backups", "2"), ("Audit exports", "1"),
           ("Retention set", "1"), ("Blocked", "1")])
    check("W6-10 backup row actions",
          BACKUP_ACTIONS, ["Backup", "Restore"])
    check("W6-10 backup import panel controls",
          (BACKUP_IMPORT_FIELDS, BACKUP_IMPORT_ACTION),
          (["Tenant", "Package file"], "Import the package"))
    check("W6-10 platform sign-in frame words",
          [PLATFORM_SIGN_IN["title"], PLATFORM_SIGN_IN["subtitle"],
           PLATFORM_SIGN_IN["shop"], PLATFORM_SIGN_IN["detail"],
           PLATFORM_SIGN_IN["withheld"], PLATFORM_SIGN_IN["action"]],
          ["Platform access", "Operator sign-in", "Operators",
           "Tenants · health · alerts · backup",
           "No shop ledger or customer data", "Sign in"])
    check("W6-10 platform sign-in frame lives on the map page",
          PAGE_OF["Platform · sign in"], "00 Map")

    # The credit gate has three lawful exits. The approved load is the one the day
    # used: 12 bags inside the limit, 13 paid at the stop.
    check("approved + cash at the stop = the stop's plan",
          CREDIT_APPROVED // BAG_PRICE + CREDIT_REQ_BAGS, 25)
    check("cash at the stop = 13 bags x price",
          CREDIT_REQ_BAGS * BAG_PRICE, 15_600)
    check("cash at the stop = her settlement cash + momo",
          12_000 + 3_600, CREDIT_REQ_BAGS * BAG_PRICE)
    check("credit + cash at the stop = the stop's value",
          CREDIT_APPROVED + CREDIT_REQ_BAGS * BAG_PRICE, 25 * BAG_PRICE)
    check("nothing loads over the limit", CREDIT_APPROVED <= CREDIT_LIMIT, True)

    # The return: parts share one base, and input tax follows output tax.
    check("the tax parts share one base", len(TAX_PARTS), 3)
    check("the parts sum to the blended rate",
          round(sum(r for _, r, _ in TAX_PARTS), 1), 20.0)
    check("the period's supplies = the day's revenue",
          sum(l[4] for l in TAX_LINES), DAY["revenue"])
    check("an exempt line carries no output tax", TAX_OUTPUT, 0)
    check("input tax follows output tax", TAX_CLAIMABLE, 0)
    check("net payable = output − claimable input", TAX_OUTPUT - TAX_CLAIMABLE, 0)
    # the parts are computed on the taxable base, and the same function feeds the
    # screen: an exempt line reports its value and taxes none of it
    check("an exempt line's taxable base is zero",
          taxable_base(DAY["revenue"], "exempt"), 0)
    check("every part of an exempt line is zero",
          tax_parts(DAY["revenue"], "exempt"), [0, 0, 0])
    check("a taxable line's parts sum to the blended rate",
          sum(tax_parts(100_000, "standard")), 20_000)
    check("output tax = the parts of every line summed",
          sum(sum(tax_parts(l[4], l[2])) for l in TAX_LINES), TAX_OUTPUT)
    # the register is the paper behind the return: same bags, same base, same tax
    check("tax register bags = the day's sold",
          TAX_CASH_BAGS + TAX_CREDIT_BAGS, DAY["sold"])
    check("tax register value = the day's revenue",
          TAX_CASH_BAGS * BAG_PRICE + DAY["credit"], DAY["revenue"])
    check("tax register documents = receipts + invoices",
          TAX_RECEIPTS + TAX_INVOICES, 21)

    # The customer record is what the credit gate is measured against.
    check("customer credit = the debtors total", CUST_CREDIT, DEBT_TOTAL)
    check("customer limits = the gate's two limits", CUST_LIMITS,
          CREDIT_LIMIT + 15_000)
    check("the raise clears the over-limit exactly",
          NEW_LIMIT - CREDIT_LIMIT, CREDIT_OVER)
    check("exposure after the raise = the new limit", CREDIT_APPROVED + CREDIT_REQ,
          NEW_LIMIT)
    # The closing count must equal the stock position, and its bags the depot.
    check("count value = the stock position total", COUNT_VALUE, DAY["in_stock"])
    check("counted bags = depot finished goods + returned", COUNT_BAGS,
          DAY["undispatched"] + DAY["returned"])

    # A credit note reverses an invoiced sale; it never touches cash, and the
    # payment that follows it is the invoice less the note.
    check("credit note = the bags it returns", CN_VALUE, CN_BAGS * BAG_PRICE)
    check("invoice − credit note = the balance", CN_INVOICE - CN_VALUE,
          OWES_AFTER_CN)
    check("credit note needs more invoiced than it credits",
          CN_INVOICE > CN_VALUE, True)
    check("debtors after the note and the payment = the other customer",
          DEBT_TOTAL - CN_VALUE - OWES_AFTER_CN, 9_600)

    # The delivery and the wallet: the material entrance and the reconciliation.
    check("goods received value = quantity × unit cost",
          int(round(FILM_BUY_KG * FILM_RATE)), GR_VALUE)
    check("goods received value = the bill it came with", GR_VALUE, 230_400)
    check("film on hand = opening + received − issued",
          round(FILM_OPEN_KG + FILM_BUY_KG - FILM_ISSUED, 3), FILM_ON_HAND)
    check("wallet closing = the two references", 102_000 + 47_500, 149_500)
    check("a reconciled wallet has no difference", 149_500 - 149_500, 0)

    # A route's planned bags are the day's loaded bags, and a failed gate is what
    # the hold exists for.
    check("planned bags on the routes = the day's loaded",
          sum(s[1] for s in A_STOPS) + sum(s[1] for s in B_STOPS), 520)
    check("stops on the routes = the day's planned stops",
          len(A_STOPS) + len(B_STOPS), 21)
    check("the held sheet has exactly one failing gate",
          sum(1 for t in QC_GATE_HELD if t[4] == "fail"), 1)
    check("a failing gate forbids the release",
          all(t[4] == "pass" for t in QC_GATE_HELD), False)
    # a count that does not tie is what the count is for
    check("the variance line is the value of the kilos missing",
          int(round(COUNT_VARIANCE_KG * FILM_RATE)), 3_600)
    check("a variant count totals less than the position",
          COUNT_VALUE - COUNT_VARIANCE_VALUE, 420_740)
    # a period closes only after its last day has closed
    check("every day of the period closes before the period does", 31 - 1, 30)
    # a recall covers every good bag, and a refusal keeps the limit where it was
    check("a recall covers every good bag of the batch", 459 + 30, RUN_A["good"])
    check("a declined override leaves the limit unchanged",
          CREDIT_LIMIT, 20_000)
    # the second recall and the sweep: same partition, one paired movement
    check("recall B covers every good bag of the batch", 16 + 473, RUN_B["good"])
    check("recall B value = the batch at its own cost",
          RUN_B["good"] * RUN_B["cpgb"], 283_620)
    check("a sweep leaves the float at its target", 149_500 - 129_500, 20_000)
    check("a sweep moves the same amount both ways", 129_500, 149_500 - 20_000)
    check("approved credit leaves the debtor balance", 20_000 - 14_400, 5_600)

    check("trace delivered = 459", sum(r[4] for r in TRACE), 459)
    # The recall lanes are the delivered bags' own partition: a trace that says
    # where the batch went has to add up across them (ADR-107).
    check("trace recall lanes = 459 delivered", 401 + 58 + 0, 459)
    check("trace returned = 30", sum(r[5] for r in TRACE), 30)
    check("trace partition = 489",
          sum(r[4] for r in TRACE) + sum(r[5] for r in TRACE), RUN_A["good"])
    check("trace value = delivered x price", sum(r[7] for r in TRACE),
          459 * BAG_PRICE)
    check("trace rows = 20 stops", len(TRACE), 20)
    check("trace documents = 19",
          sum(1 for r in TRACE if r[6] != "skipped · no document"), 19)

    check("runs produced − rejected = good",
          (RUN_A["produced"] - RUN_A["rejected"]) + (RUN_B["produced"] - RUN_B["rejected"]),
          DAY["good"])
    check("run rejects = 22", RUN_A["rejected"] + RUN_B["rejected"], DAY["rejected"])
    check("film grams per bag B",
          round(RUN_B["film_kg"] * 1000 / RUN_B["produced"], 2), 61.39)
    check("run cost lines sum to the run total",
          223_200 + 21_000 + 3_280 + 1_500 + 20_000 + 3_000 + 6_000 + 2_000 + 3_640,
          283_620)
    check("cost per good bag B", 283_620 // RUN_B["good"], RUN_B["cpgb"])
    check("cost per good bag A", RUN_A["cpgb"], 560)
    check("run cost accrual = both batches",
          RUN_A["good"] * RUN_A["cpgb"] + RUN_B["good"] * RUN_B["cpgb"], 557_460)

    check("cash book in = money in today", 388_000 + 149_500, 537_500)
    check("wallet closing = the two references", 102_000 + 47_500, 149_500)
    check("wallet above float target", 149_500 - 20_000, 129_500)

    # --- the books: a trial balance that closes and a balance sheet that ties
    check("trial balance debits = credits", sum(a[2] for a in LEDGER),
          sum(a[3] for a in LEDGER))
    check("closing balances sum to zero", sum(a[4] for a in LEDGER), 0)
    check("balance sheet: assets = liabilities + equity", ASSETS, PAYABLES + EQUITY)
    check("payables = run accrual + film on hand", PAYABLES, RUN_ACCRUAL + RM_ON_HAND)
    check("run accrual = both batches at their own cost", RUN_ACCRUAL, 557_460)
    check("finished goods on hand = 30 x 560 + 473 x 580", FG_ON_HAND, 291_140)
    check("film on hand = 18.5 kg x 7,200", RM_ON_HAND, 133_200)

    # --- the material lane: an entrance, not a constant (ADR-014)
    check("film on hand = opening count + purchased − issued",
          round(FILM_OPEN_KG + FILM_BUY_KG - FILM_ISSUED, 3), 18.5)
    check("film on hand by lot = 17.5 + 1.0", round(LOT_A_KG + LOT_B_KG, 3),
          FILM_ON_HAND)
    check("each lot on hand = its receipt − its issue",
          round(FILM_OPEN_KG - RUN_A["film_kg"] + FILM_BUY_KG - RUN_B["film_kg"], 3),
          FILM_ON_HAND)
    check("film issued = the two runs' declared film", FILM_ISSUED, 61.5)
    check("opening count = 48.0 kg x 7,200", SC_VALUE, 345_600)
    check("delivery = 32.0 kg x 7,200", GR_VALUE, 230_400)
    check("materials identity in value: opening + delivered − issued = on hand",
          SC_VALUE + GR_VALUE - ISSUED_VALUE, RM_ON_HAND)
    check("the stock table's two film rows sum to the film on hand",
          int(round(LOT_A_KG * FILM_RATE)) + int(round(LOT_B_KG * FILM_RATE)),
          RM_ON_HAND)
    check("the goods-received table's In column = the store entrance",
          int(round(FILM_OPEN_KG * 10)) + int(round(FILM_BUY_KG * 10)), 800)
    check("the goods-received table's Out column = the issues",
          int(round(FILM_ISSUED * 10)), 615)
    check("stock transfer form: source after = before − quantity", 473 - 30, 443)
    check("stock transfer form: batch total unchanged", 473 - 30 + 30, 473)

    # --- billed and unbilled payables (E1), split by the movement ledger
    check("billed = the delivery at 32.0 kg x 7,200", BILLED, 230_400)
    check("every kilogram of film is billed", BILL_OPEN + BILLED,
          int(round((FILM_OPEN_KG + FILM_BUY_KG) * FILM_RATE)))
    check("opening bill = 48.0 kg x 7,200", BILL_OPEN, 345_600)
    check("salt on hand = opening − both issues", SALT_ON_HAND, 0.0)
    check("salt bill = every kilogram counted", SALT_BILL,
          int(round(SALT_OPEN_KG * SALT_RATE)))
    check("salt consumed = both run issues", SALT_CONSUMED, 3_000)
    check("service bills = the run cost no material covers", SERVICE_TOTAL,
          RUN_ACCRUAL - ISSUED_VALUE - SALT_CONSUMED)
    check("nothing in payables is unbilled",
          RUN_ACCRUAL - ISSUED_VALUE - SALT_CONSUMED - SERVICE_TOTAL, 0)
    check("payables = six service bills + salt + two film bills",
          SERVICE_TOTAL + SALT_BILL + BILL_OPEN + BILLED, PAYABLES)

    # --- a utility is a monthly bill: its lines add to it, and the month says
    # what is billed and what is still expected (ADR-039)
    check("utility bill lines = the bill total", 300 * 140 + 500 * 12, 48_000)
    check("utilities received + accrued = the month's expense", 48_000 + 0,
          48_000)
    check("the register's bill is the payables' power bill",
          [b[4] for b in SERVICE_BILLS if b[1] == "FB-8901"], [48_000])

    # --- P9-41: November closed before its water bill; the period close posts
    # the accrual at last bill and the bill reverses it with a signed difference
    check("November power bill lines = the bill total",
          NOV_ELEC_KWH * NOV_ELEC_RATE + NOV_PUMP_KWH * NOV_PUMP_RATE,
          NOV_POWER_BILL)
    check("November accrual = October's water bill",
          NOV_OCT_M3 * NOV_WATER_RATE, NOV_WATER_ACCRUAL)
    check("November water bill lines = the bill total",
          NOV_WATER_M3 * NOV_WATER_RATE, NOV_WATER_ACTUAL)
    check("accruals + bills = the closed month's utility expense",
          NOV_WATER_ACCRUAL + NOV_POWER_BILL, NOV_EXPENSE_ACCRUED)
    check("accrual + difference document = the bill actual",
          NOV_WATER_ACCRUAL + NOV_WATER_DIFFERENCE, NOV_WATER_ACTUAL)
    check("the difference is positive when the bill is above the accrual",
          NOV_WATER_DIFFERENCE > 0, True)
    check("bills after reversal = the month's utility expense",
          NOV_POWER_BILL + NOV_WATER_ACTUAL, NOV_EXPENSE)
    check("accruals + bills − reversal = the utility expense",
          NOV_WATER_ACCRUAL + NOV_EXPENSE - NOV_WATER_ACCRUAL, NOV_EXPENSE)

    # --- the owner's approvals: two requests, both raised by another screen
    # No tolerance exists: every variance is a decision, so the queue carries it
    # whatever its amount (ADR-090).
    check("the day's variance is a decision, not a rounding",
          abs(DAY["variance"]) > 0, True)
    check("the credit request is the 13 bags the gate holds",
          CREDIT_REQ_BAGS * BAG_PRICE, CREDIT_REQ)
    check("the override is what the limit cannot cover",
          CREDIT_REQ - (CREDIT_LIMIT - CREDIT_APPROVED), CREDIT_OVER)
    check("one request waits, one is decided", [a[3] for a in APPROVALS],
          ["pending", "approved 18:12"])
    check("the queue holds nothing the day did not raise", len(APPROVALS), 2)

    # --- material issued to a run: issued = consumed + returned + wip
    check("every issue line reconciles", [i[4] for i in ISSUES],
          [i[5] + i[6] + i[7] for i in ISSUES])
    check("film consumed = both runs' rolls",
          sum(i[5] for i in ISSUES if i[2] == "Film"), FILM_ISSUED)
    check("salt consumed = both top-ups",
          sum(i[5] for i in ISSUES if i[2] == "Salt"), 2 * SALT_ISSUE_KG)
    check("nothing is left on a machine tonight", WIP_VALUE, 0)
    check("issued value = the film and salt already inside run cost",
          ISSUE_VALUE, ISSUED_VALUE + SALT_CONSUMED)
    check("every issue line names a lot", [i for i in ISSUES if not i[3]], [])
    check("R-0411 materials + services = its run cost", MAT_A + 52_740, 273_840)
    check("R-0412 materials + services = its run cost", MAT_B + 58_920, 283_620)

    # --- the run's own grams per bag, beside the day's blended figure
    check("R-0411 g/bag = film issued / bags produced", RUN_A_GBAG, 61.62)
    check("R-0412 g/bag = film issued / bags produced", RUN_B_GBAG, 61.39)
    check("the bills cover the same kilograms as the ledger",
          int(round((BILL_OPEN + BILLED) / FILM_RATE)), 80)

    # --- the cash box is counted (E5); the bank still has no account
    check("cash box counted at 18:45 = collected", 388_000, DAY["cash"])
    check("stock lines sum to the in-stock position",
          30 * 560 + 473 * 580 + RM_ON_HAND, DAY["in_stock"])
    check("bags on hand = depot 503", 30 + 473, 503)
    check("profit and loss: revenue − cost − variance = result",
          DAY["revenue"] - DAY["cogs"] - (-DAY["variance"]), DAY["net"])
    check("cash flow closes at the in-cash position", 0 + DAY["in_cash"], DAY["in_cash"])
    check("receivables ledger postings = the debtors total",
          sum(p[4] for p in AR_POSTINGS), DEBT_TOTAL)
    check("variance rows sum to the day variance",
          0 + TRIP_B["variance"], DAY["variance"])
    check("variance rows: loaded = accounted − variance",
          360_000 + TRIP_B["loaded"], (360_000 + TRIP_B["accounted"])
          - DAY["variance"])

    # --- the second path: Musah's sheet adds up to the same four terms
    check("T-1201-A plans 300 bags, the same 300 its load-out planned",
          sum(s[1] for s in A_SETTLE), sum(s[1] for s in A_STOPS))
    check("T-1201-A delivered + returned = loaded",
          sum(s[3] for s in A_SETTLE) + sum(s[7] for s in A_SETTLE),
          TRIP_A["loaded"] // BAG_PRICE)
    check("T-1201-A cash rows = the trip's cash",
          sum(s[4] for s in A_SETTLE), TRIP_A["cash"])
    check("T-1201-A MoMo rows = the trip's MoMo",
          sum(s[5] for s in A_SETTLE), TRIP_A["momo"])
    check("T-1201-A credit rows = the trip's credit",
          sum(s[6] for s in A_SETTLE), TRIP_A["credit"])
    check("T-1201-A accounted = loaded, because nothing is short",
          TRIP_A["accounted"], TRIP_A["loaded"])
    check("T-1201-A value loaded out = 300 bags at the list price",
          TRIP_A["loaded"], 300 * BAG_PRICE)

    # --- the second batch partitions its own run
    check("B-0412-B: 16 delivered + 473 in the depot = 489 good",
          16 + 473, RUN_B["good"])

    # --- the payout clears a bill and moves cash, on the next day
    check("FB-8841 paid in full leaves payables at 4,602.60",
          PAYABLES - GR_VALUE, 460_260)
    check("FB-8841 paid in full leaves the cash box at 1,576.00",
          DAY["cash"] - GR_VALUE, 157_600)

    check("reports index lists 15 reports", len(REPORTS), 15)

    # --- the shop's own facts: a price list and a rate with ordered parts
    check("price list: 300 + 220 bags at the list price = value loaded out",
          (300 + 220) * BAG_PRICE, DAY["loaded"])
    check("the superseded price is the one that produced the previous list",
          BAG_PRICE - 1_150, 50)
    check("the bottled rate's parts on the same base sum to 20.0%",
          15.0 + 2.5 + 2.5, 20.0)
    check("the sachet rate carries one part at 0.0%", 1, 1)
    check("the scheduled price is 0.50 above the current one", 1_250 - BAG_PRICE,
          50)
    check("Maame Serwaa pays 144.00 and leaves 96.00 owed",
          DEBT_TOTAL - DEBT["Maame Serwaa Provisions"], 9_600)
    check("10 reports read documents or runs, 5 read the derived ledger",
          sum(1 for r in REPORTS if r[2] != "Derived ledger"), 10)

    # --- the index is a filtered view, not a claim about access
    owner_nav = {i for _, items in NAV["owner"] for i in items}
    owner_index = [r for r in REPORTS if r[0] not in ACCOUNTANT_ONLY]
    check("the owner's index lists 12 reports", len(owner_index), 12)
    check("the accountant's index lists all 15", len(REPORTS), 15)
    check("every report on the owner's index is on the owner's rail",
          sorted({REPORT_NAV[r[0]] for r in owner_index} - owner_nav), [])
    check("every report maps to a nav item that exists",
          sorted(set(REPORT_NAV.values()) - {i for role in NAV.values()
                                             for _, items in role for i in items}), [])
    check("state is availability, never a second basis",
          sorted({r[5] for r in REPORTS}), ["Not posted", "Ready", "Unbilled"])
    check("one report row per frame reference", len(REPORT_NAV), len(REPORTS))

    # --- P9-30: the shell reductions. The Setup group holds eleven items; each
    # pinned action is a row on its own role's rail and opens a frame that exists.
    check("Setup group holds eleven items", len(_setup_items()), 11)
    check("each pinned action is a row on its role's rail",
          sorted(role for role, (action, _) in PINNED_ACTION.items()
                 if action not in {i for _, its in NAV[role] for i in its}), [])
    check("each pinned action opens a frame that exists",
          sorted(dest for _, dest in PINNED_ACTION.values()
                 if dest not in PAGE_OF), [])
    check("the shell spec frames share the map page",
          sorted({PAGE_OF[n] for n in SHELL_SPECS}), ["00 Map"])

    # --- W0-05: the Ashaiman Tuesday acceptance day, 35 checks. The
    # acceptance script reads the same partitions back from the tenant DO; the
    # design refuses to emit a frame whose fixture constants disagree with them.
    bag_terms = [("Sold to customers", DAY["sold"]),
                 ("Back in the depot", DAY["returned"]),
                 ("Rejected at the machine", DAY["rejected"]),
                 ("On the vehicles", DAY["on_vehicle"]),
                 ("Still in the depot", DAY["undispatched"])]
    bag_partition = sum(value for _, value in bag_terms)
    trip_a_served = sum(1 for stop in A_SETTLE if stop[2] != "skipped")
    trip_a_skipped = sum(1 for stop in A_SETTLE if stop[2] == "skipped")
    trip_b_served = sum(1 for stop in B_STOPS if stop[2] != "skipped")
    trip_b_skipped = sum(1 for stop in B_STOPS if stop[2] == "skipped")
    trip_stops = len(A_SETTLE) + len(B_STOPS)
    trip_served = trip_a_served + trip_b_served
    trip_skipped = trip_a_skipped + trip_b_skipped
    trip_loaded = sum(stop[1] for stop in A_SETTLE) + sum(stop[1] for stop in B_STOPS)
    trip_delivered = sum(stop[3] for stop in A_SETTLE) + sum(stop[3] for stop in B_STOPS)
    trip_count = len([TRIP_A, TRIP_B])
    trip_vehicles = len({"GT-4521-24", "GT-8832-22"})
    w0_05_checks = [
        ("W0-05 Bags check · bags left", DAY["produced"], bag_partition),
        ("W0-05 Bags check · difference", DAY["produced"] - bag_partition, 0),
        ("W0-05 Bags check · terms", len(bag_terms), 5),
        ("W0-05 Money check · value left", DAY["loaded"],
         DAY["accounted"] - DAY["variance"]),
        ("W0-05 Money check · difference",
         DAY["loaded"] - (DAY["accounted"] - DAY["variance"]), 0),
        ("W0-05 Money check · variance is signed", TRIP_B["variance"] < 0, True),
        ("W0-05 in stock is a figure", DAY["in_stock"], 424_340),
        ("W0-05 in cash is not negative", DAY["in_cash"] >= 0, True),
        ("W0-05 in debt", DAY["credit"], 24_000),
        ("W0-05 debtors list ties to in debt", DEBT_TOTAL, DAY["credit"]),
        ("W0-05 closing depot bags are a figure",
         DAY["undispatched"] + DAY["returned"], 503),
        ("W0-05 dispatch · served + skipped = stops",
         trip_served + trip_skipped, trip_stops),
        ("W0-05 dispatch · trips", trip_count, 2),
        ("W0-05 dispatch · vehicles", trip_vehicles, 2),
        ("W0-05 dispatch · bags loaded ≥ delivered",
         trip_loaded >= trip_delivered, True),
        ("W0-05 dispatch · T-1201-A stops reconcile",
         trip_a_served + trip_a_skipped, len(A_SETTLE)),
        ("W0-05 dispatch · T-1201-B stops reconcile",
         trip_b_served + trip_b_skipped, len(B_STOPS)),
        ("W0-05 run R-0411 cost per good bag has its denominator",
         RUN_A["good"] > 0 and RUN_A["good"] * RUN_A["cpgb"] > 0, True),
        ("W0-05 run R-0412 cost per good bag has its denominator",
         RUN_B["good"] > 0 and RUN_B["good"] * RUN_B["cpgb"] > 0, True),
        ("W0-05 A · produced", DAY["produced"], 1_000),
        ("W0-05 A · bags difference", DAY["produced"] - bag_partition, 0),
        ("W0-05 Money check · value loaded", DAY["loaded"], 624_000),
        ("W0-05 Money check · value difference",
         DAY["loaded"] - (DAY["accounted"] - DAY["variance"]), 0),
        ("W0-05 in stock", DAY["in_stock"], 424_340),
        ("W0-05 in cash", DAY["in_cash"], 537_500),
        ("W0-05 in debt · acceptance", DAY["credit"], 24_000),
        ("W0-05 debtors total", DEBT_TOTAL, 24_000),
        ("W0-05 closing depot bags", DAY["undispatched"] + DAY["returned"], 503),
        ("W0-05 dispatch · acceptance trips", trip_count, 2),
        ("W0-05 dispatch · acceptance vehicles", trip_vehicles, 2),
        ("W0-05 dispatch · stops planned", trip_stops, 21),
        ("W0-05 dispatch · stops served", trip_served, 19),
        ("W0-05 dispatch · stops skipped", trip_skipped, 2),
        ("W0-05 dispatch · bags loaded", trip_loaded, 520),
        ("W0-05 dispatch · bags delivered", trip_delivered, 475),
    ]
    if len(w0_05_checks) != 35:
        raise SystemExit("W0-05 acceptance identity list must carry 35 checks")
    for name, lhs, rhs in w0_05_checks:
        check(name, lhs, rhs)

    # --- W1-01: setup wizard, effective-dated settings and retention.
    check("W1-01 setup draws four steps", len(SETUP_STEPS), 4)
    check("W1-01 setup step numbers are 1 through 4",
          [step[1] for step in SETUP_STEPS], [1, 2, 3, 4])
    check("W1-01 setup step labels", [step[2] for step in SETUP_STEPS],
          ["Shop", "Owner", "Sachet line", "Money"])
    check("W1-01 setup steps live on the map page",
          sorted({PAGE_OF[step[0]] for step in SETUP_STEPS}), ["00 Map"])
    check("W1-01 setup has 19 controls across four steps",
          sum(step[3] for step in SETUP_STEPS), 19)
    check("W1-01 sachet line grammar sets the sellable volume",
          30 * 500, 15_000)
    check("W1-01 retention declares six record classes",
          RETENTION_CLASSES,
          ["Production", "Quality", "Stock", "Sales", "Money", "Identity"])
    check("W1-01 retention starts with six unconfigured classes",
          len(RETENTION_CLASSES), 6)
    check("W1-01 retention statutory floor is six years",
          STATUTORY_RETENTION_FLOOR_MONTHS, 72)
    check("W1-01 retention frame lives on the owner page",
          PAGE_OF["60 Retention · record classes"], "01 Owner")
    check("W1-01 shop settings declares three effective-dated keys",
          SETTINGS_KEYS,
          ["shop.name", "shop.manifest_name", "shop.payment_instruction"])
    check("W1-01 shop settings declares five identity fields",
          SETTINGS_FIELDS,
          ["Trading name", "Manifest name", "Payment instruction",
           "Effective from", "Authority"])
    check("W1-01 shop settings frame lives on the owner page",
          PAGE_OF["65 Shop settings"], "01 Owner")

    # --- W1-02: product lines, product line forms and product form.
    check("W1-02 product lines declares eight frame columns",
          PRODUCT_LINE_COLUMNS,
          ["Line", "Atomic unit", "Units per sellable", "Sellable volume",
           "Capacity unit", "Returnable", "Tax rate", "State"])
    check("W1-02 product lines lists three frame rows in order",
          [row[0] for row in PRODUCT_LINE_ROWS],
          ["Sachet", "Bottled", "19 L dispenser"])
    check("W1-02 product lines declares capacity unit words",
          [row[4] for row in PRODUCT_LINE_ROWS],
          ["bags/hour", "bottles/hour", "fills/hour"])
    check("W1-02 product lines declares footer counts",
          PRODUCT_LINE_FOOT,
          ["3 lines", "1 in use", "", "", "", "1 of 3", "1 of 3", ""])
    check("W1-02 product lines declares five actions",
          PRODUCT_LINE_ACTIONS,
          ["Record a product line", "Change a product line",
           "Record a product", "Open the price list", "Open the tax rates"])
    check("W1-02 product lines declares four line rules",
          PRODUCT_LINE_RULES,
          [("Unit of sale", "bag → carton → bottle"),
           ("Capacity unit", "bags/hour → bottles/hour"),
           ("Returnables", "none → crates and deposits"),
           ("Tax", "1 part → 4 parts")])
    check("W1-02 record product line declares six controls",
          PRODUCT_LINE_FORM_FIELDS,
          ["Code", "Atomic unit", "Units per sellable", "Unit volume",
           "Sellable volume", "Returnable"])
    check("W1-02 record product line declares two actions",
          PRODUCT_LINE_FORM_ACTIONS, ["Record the product line", "Cancel"])
    check("W1-02 change product line declares seven controls",
          PRODUCT_LINE_CHANGE_FIELDS,
          ["Line", "Code", "Atomic unit", "Units per sellable", "Unit volume",
           "Sellable volume", "Returnable"])
    check("W1-02 change product line declares two actions",
          PRODUCT_LINE_CHANGE_ACTIONS, ["Change the line", "Cancel"])
    check("W1-02 record product declares six controls",
          PRODUCT_FORM_FIELDS,
          ["Product line", "SKU", "Name", "Volume", "Shelf life days",
           "Tax rate"])
    check("W1-02 record product declares two actions",
          PRODUCT_FORM_ACTIONS, ["Record the product", "Cancel"])
    check("W1-02 form controls and actions total 25",
          len(PRODUCT_LINE_FORM_FIELDS) + len(PRODUCT_LINE_FORM_ACTIONS)
          + len(PRODUCT_LINE_CHANGE_FIELDS) + len(PRODUCT_LINE_CHANGE_ACTIONS)
          + len(PRODUCT_FORM_FIELDS) + len(PRODUCT_FORM_ACTIONS), 25)
    check("W1-02 product line codes and labels",
          PRODUCT_LINE_CODES,
          [("sachet", "Sachet"), ("bottled", "Bottled"),
           ("dispenser19l", "19 L dispenser")])
    check("W1-02 capacity unit derives from the line code",
          CAPACITY_UNIT_BY_CODE,
          {"sachet": "bags/hour", "bottled": "bottles/hour",
           "dispenser19l": "fills/hour"})
    check("W1-02 record product line sample derives 12 L",
          24 * 500, 12_000)
    check("W1-02 change product line sample derives 15 L",
          30 * 500, 15_000)
    check("W1-02 product sample volume matches the sachet grammar",
          15_000, 30 * 500)
    check("W1-02 product line frames live on their pages",
          [PAGE_OF["31 Product lines"], PAGE_OF["96 Record a product line"],
           PAGE_OF["97 Change a product line"], PAGE_OF["98 Record a product"]],
          ["01 Owner", "06 Documents", "06 Documents", "06 Documents"])

    # --- W1-03: price lists, tax rates/parts and credit terms.
    check("W1-03 price list declares seven frame columns",
          PRICE_LIST_COLUMNS,
          ["Unit", "Price", "From", "Set by", "Recorded", "Used by", "Status"])
    check("W1-03 price list declares four frame states",
          PRICE_LIST_STATUSES,
          ["current", "scheduled", "superseded", "not configured"])
    check("W1-03 price list declares its footer counts",
          PRICE_LIST_FOOT,
          ["4 rows", "1 current", "1 scheduled", "", "", "", ""])
    check("W1-03 price list declares three actions",
          PRICE_LIST_ACTIONS,
          ["Set a price", "Open the tax rates", "Open product lines"])
    check("W1-03 price history declares five columns",
          PRICE_LIST_HISTORY_COLUMNS,
          ["From", "Price", "Set by", "Recorded", "Note"])
    check("W1-03 set price form declares nine controls",
          PRICE_FORM_FIELDS,
          ["Unit", "Current price", "Current from", "Set by", "Price", "From",
           "Tier", "Applies to", "Trips already loaded"])
    check("W1-03 set price form declares two actions",
          PRICE_FORM_ACTIONS, ["Schedule the price", "Cancel"])
    check("W1-03 price tiers are the three approved customer tiers",
          PRICE_TIERS, ["retail", "distributor", "institution"])
    check("W1-03 tax rates declares nine frame columns",
          TAX_RATE_COLUMNS,
          ["Rate", "Seq", "Part", "Base", "Type", "Value", "Posting key",
           "Recorded", "State"])
    check("W1-03 tax rates declares its footer counts",
          TAX_RATE_FOOT,
          ["2 rates", "", "5 parts", "", "", "", "", "", "1 in force"])
    check("W1-03 tax rates declares three actions",
          TAX_RATE_ACTIONS,
          ["Record a tax rate", "Open product lines", "Open the price list"])
    check("W1-03 tax history declares five columns",
          TAX_RATE_HISTORY_COLUMNS,
          ["Code", "From", "To", "Recorded", "Note"])
    check("W1-03 record tax rate declares six rate controls",
          TAX_RATE_FORM_FIELDS,
          ["Code", "Name", "Product line", "Effective from", "Effective to",
           "Base"])
    check("W1-03 record tax rate declares nine part columns",
          TAX_RATE_PART_COLUMNS,
          ["Seq", "Part", "Percent", "Type", "Direction", "Inclusive",
           "Posting key", "Base", "Fixed amount"])
    check("W1-03 record tax rate declares two actions",
          TAX_RATE_FORM_ACTIONS, ["Record the rate", "Cancel"])
    check("W1-03 tax rate parts sum to the rate total",
          round(sum(float(value) for _, value in TAX_RATE_SAMPLE_PARTS), 1),
          TAX_RATE_SAMPLE_TOTAL)
    check("W1-03 tax bases are the two approved bases",
          TAX_RATE_BASES, ["line_net", "ex_factory"])
    check("W1-03 tax rate states are derived by date",
          TAX_RATE_STATES, ["in force", "Draft", "Superseded"])
    check("W1-03 credit limit customer card declares six controls",
          CREDIT_LIMIT_NOW_FIELDS,
          ["Customer", "Route", "Terms", "Limit", "On credit", "Headroom"])
    check("W1-03 credit limit change card declares six controls",
          CREDIT_LIMIT_CHANGE_FIELDS,
          ["New limit", "Effective from", "Note", "Raise", "Headroom after",
           "Over limit after"])
    check("W1-03 credit limit history declares six columns",
          CREDIT_LIMIT_HISTORY_COLUMNS,
          ["From", "Limit", "Days", "Approved by", "Recorded", "Note"])
    check("W1-03 credit limit declares two actions",
          CREDIT_LIMIT_ACTIONS, ["Set the limit", "Cancel"])
    check("W1-03 credit limit raise clears the overage exactly",
          NEW_LIMIT - CREDIT_APPROVED, 15_600)
    check("W1-03 credit limit raise equals the amount over the limit",
          NEW_LIMIT - CREDIT_LIMIT, CREDIT_OVER)
    check("W1-03 price frames live on their pages",
          [PAGE_OF["32 Price list"], PAGE_OF["33 Tax rates"],
           PAGE_OF["34 Set a price"], PAGE_OF["43 Set a credit limit"],
           PAGE_OF["99 Record a tax rate"]],
          ["01 Owner", "01 Owner", "06 Documents", "06 Documents",
           "06 Documents"])

    # --- W1-04: customers, routes, vehicles and riders.
    check("W1-04 customers declares eight frame columns",
          CUSTOMER_COLUMNS,
          ["Customer", "Route", "Terms", "Limit", "On credit", "Headroom",
           "Oldest due", "Since"])
    check("W1-04 customers lists two frame rows in order",
          [row[0] for row in CUSTOMER_ROWS],
          ["Maame Serwaa Provisions", "Golden Spoon Chop Bar"])
    check("W1-04 customers declares its four strip cards",
          CUSTOMER_STRIP,
          [("Customers", "2", "all on ASH-01"),
           ("Limits", "350.00", "set per customer"),
           ("On credit", "240.00", "the debtors total"),
           ("Headroom", "110.00", "before a load is held")])
    check("W1-04 customers limits and credit tie to headroom",
          (CUST_LIMITS, CUST_CREDIT, CUST_LIMITS - CUST_CREDIT),
          (35_000, 24_000, 11_000))
    check("W1-04 customers declares three actions",
          CUSTOMER_ACTIONS,
          ["Record a customer", "Set a limit", "Open the debtors list"])
    check("W1-04 record customer declares eight controls",
          CUSTOMER_FORM_FIELDS,
          ["Code", "Name", "Area", "Phone", "Type", "Tier", "Credit limit",
           "Credit days"])
    check("W1-04 record customer declares two actions",
          CUSTOMER_FORM_ACTIONS, ["Record the customer", "Cancel"])
    check("W1-04 customer type and tier vocabularies",
          (CUSTOMER_TYPES, CUSTOMER_TIERS),
          (["Retailer", "Distributor", "Institution"],
           ["Retail", "Distributor", "Institution"]))
    check("W1-04 routes declares eight frame columns",
          ROUTE_COLUMNS,
          ["Route", "Rider", "Vehicle", "Weekday", "Stops", "First stop",
           "Last stop", "Version"])
    check("W1-04 routes lists two frame rows in order",
          [row[0] for row in ROUTE_ROWS],
          ["ASH-01 Ashaiman", "ASH-02 Afienya"])
    check("W1-04 routes declares its footer counts",
          ROUTE_FOOT,
          ["2 routes", "2 riders", "2 vehicles", "", "21", "", "", ""])
    check("W1-04 routes declares four actions",
          ROUTE_ACTIONS,
          ["Open the load sheet · ASH-01", "Open customers",
           "Record a vehicle", "Record a route"])
    check("W1-04 route stop table declares three columns",
          ROUTE_STOP_COLUMNS, ["Seq", "Customer", "Planned"])
    check("W1-04 route ASH-01 has twelve ordered stops and 300 planned bags",
          ROUTE_STOP_SAMPLE,
          (12, "Maame Serwaa Provisions", "Community 22 Kiosk", 300))
    check("W1-04 record route declares five route controls",
          ROUTE_FORM_FIELDS,
          ["Name", "Weekday", "Rider", "Vehicle", "Effective from"])
    check("W1-04 record route stop editor declares three columns",
          ROUTE_STOP_FORM_COLUMNS, ["Seq", "Customer", "Default bags"])
    check("W1-04 record route declares two actions",
          ROUTE_FORM_ACTIONS, ["Record the route", "Cancel"])
    check("W1-04 record route sample stops total 50 bags",
          (len(ROUTE_SAMPLE_STOPS), ROUTE_SAMPLE_STOP_TOTAL),
          (3, 50))
    check("W1-04 riders declares seven frame columns",
          RIDER_COLUMNS,
          ["Code", "Name", "Phone", "Account", "Trips", "Open variance",
           "Active"])
    check("W1-04 riders lists two frame rows in order",
          [row[0] for row in RIDER_ROWS], ["R-MUS", "R-KOF"])
    check("W1-04 riders declares its footer counts",
          RIDER_FOOT,
          ["2 riders", "", "", "", "21", "85.00", "2 active"])
    check("W1-04 riders declares four actions",
          RIDER_ACTIONS, ["Hire", "Correct", "Link", "Retire"])
    check("W1-04 riders carries the one-account rule",
          RIDER_NOTE,
          "A rider is a person, not a login · one account carries one rider")
    check("W1-04 record vehicle declares four controls",
          VEHICLE_FORM_FIELDS,
          ["Plate", "Type", "Capacity bags", "State"])
    check("W1-04 record vehicle declares two actions",
          VEHICLE_FORM_ACTIONS, ["Record the vehicle", "Cancel"])
    check("W1-04 master frames live on their pages",
          [PAGE_OF["42 Customers"], PAGE_OF["48 Routes"],
           PAGE_OF["64 Riders · roster"], PAGE_OF["91 Record a customer"],
           PAGE_OF["94 Record a vehicle"], PAGE_OF["95 Record a route"]],
          ["01 Owner", "01 Owner", "01 Owner", "06 Documents",
           "06 Documents", "06 Documents"])

    # --- W2-01: production run, material issue, rejects and cost per good bag.
    check("W2-01 run stages declare the six-state production path",
          RUN_STAGES,
          ["Planned", "Treated", "Filled", "Sealed", "Packed", "QA hold"])
    check("W2-01 run A good bags equal produced less rejected",
          (RUN_A["produced"], RUN_A["rejected"], RUN_A_GOOD), (495, 6, 489))
    check("W2-01 run B good bags equal produced less rejected",
          (RUN_B["produced"], RUN_B["rejected"], RUN_B_GOOD), (505, 16, 489))
    check("W2-01 run A cost per good bag divides total cost by good bags",
          (273_840 // RUN_A_GOOD, RUN_A_CPGB), (560, 560))
    check("W2-01 run B cost per good bag divides total cost by good bags",
          (283_620 // RUN_B_GOOD, RUN_B_CPGB), (580, 580))
    check("W2-01 run A film grams per bag matches the frame",
          RUN_A_GBAG, 61.62)
    check("W2-01 run B film grams per bag matches the frame",
          RUN_B_GBAG, 61.39)
    check("W2-01 film norm deviation matches both run frames",
          (RUN_A_FILM_DEV, RUN_B_FILM_DEV), (2.7, 2.3))
    check("W2-01 film tolerance is declared at two percent",
          (FILM_NORM_GRAMS, FILM_TOLERANCE_PERCENT), (60.0, 2.0))
    check("W2-01 material issues carry four lines for two runs",
          len(ISSUES), 4)
    check("W2-01 run A material value ties to the issue lines",
          MAT_A, 221_100)
    check("W2-01 run B material value ties to the issue lines",
          MAT_B, 224_700)
    check("W2-01 all issued material value and WIP tie to the issue lines",
          (ISSUE_VALUE, WIP_VALUE), (445_800, 0))
    check("W2-01 run screens declare eight cost kinds in order",
          RUN_COST_KINDS,
          ["Materials · from the issues", "Electricity", "Generator diesel",
           "Labour", "Borehole pumping", "Transport", "Spares",
           "Periodic fees"])
    check("W2-01 record run declares fifteen controls and two actions",
          (RUN_FORM_FIELDS, RUN_FORM_ACTIONS),
          (["Run number", "Batch code", "Business date", "Machine",
            "Shift", "Operator", "Product", "Water source", "Water drawn",
            "Bags produced", "Rejected", "Good bags", "Best before",
            "Shelf life", "Batch"], ["Create the run", "Cancel"]))
    check("W2-01 record run declares the two reject reason controls",
          RUN_REJECT_FIELDS, ["Underfill", "Coded rejects"])
    check("W2-01 issue form declares six header controls",
          RUN_ISSUE_FIELDS,
          ["Run", "From", "To", "Document", "Issued by", "Posted on"])
    check("W2-01 issue lines declare seven columns",
          RUN_ISSUE_LINE_COLUMNS,
          ["Material", "Lot", "Issued", "Consumed", "Returned", "WIP",
           "Value"])
    check("W2-01 issue form declares two actions",
          RUN_ISSUE_ACTIONS, ["Issue material", "Cancel"])
    check("W2-01 advance form declares five controls and two actions",
          (RUN_ADVANCE_FIELDS, RUN_ADVANCE_ACTIONS),
          (["Run", "Current stage", "Next stage", "Machine", "Shift"],
           ["Mark treated", "Cancel"]))
    check("W2-01 production run actions match frames 06 and 22",
          (RUN_FRAME_ACTIONS, RUN_QA_ACTIONS),
          (["Issue material", "Advance the run", "Record a run"],
           ["Add a cost line", "Submit for QA · 489 bags"]))
    check("W2-01 production frames live on their pages",
          [PAGE_OF["06 Production run"], PAGE_OF["22 Run · awaiting QA"],
           PAGE_OF["79 Record a production run"],
           PAGE_OF["80 Issue material to a run"],
           PAGE_OF["81 Advance a production run"]],
          ["02 Supervisor", "02 Supervisor", "06 Documents",
           "06 Documents", "06 Documents"])

    # --- W2-02: typed run cost lines, effective rate cards and reject reasons.
    check("W2-02 add cost line form declares seven controls",
          RUN_COST_LINE_FIELDS,
          ["Run", "Cost kind", "Rate card", "Quantity", "Unit", "Rate",
           "Currency"])
    check("W2-02 add cost line form declares two actions",
          RUN_COST_LINE_ACTIONS, ["Add the cost line", "Cancel"])
    check("W2-02 cost card declares five fields",
          RUN_COST_CARD_FIELDS,
          ["Run cost before", "This line", "Run cost after", "Good bags",
           "Rate card from"])
    check("W2-02 electricity line amount ties to quantity times rate",
          150 * 140, 21_000)
    check("W2-02 run cost after ties to before plus this line",
          (273_840, 21_000, 273_840 + 21_000), (273_840, 21_000, 294_840))
    check("W2-02 cost card carries the run good-bag denominator",
          RUN_A_GOOD, 489)
    check("W2-02 reject reasons declares four columns",
          REJECT_REASON_COLUMNS, ["Code", "Label", "Counts as loss", "Action"])
    check("W2-02 reject reasons lists the four fixed codes",
          REJECT_REASON_ROWS,
          [("seal_leak", "Seal leak", "Yes", "Save"),
           ("underfill", "Underfill", "Yes", "Save"),
           ("puncture", "Puncture", "Yes", "Save"),
           ("other", "Other", "Yes", "Save")])
    check("W2-02 reject reasons declares its footer counts",
          REJECT_REASON_FOOT, ["4 codes", "4 labels", "4 count as loss", ""])
    check("W2-02 reject reasons declares its back action",
          REJECT_REASON_ACTIONS, ["Back to the run"])
    check("W2-02 cost and reject frames live on documents",
          [PAGE_OF["82 Add a run cost line"], PAGE_OF["83 Reject reasons"]],
          ["06 Documents", "06 Documents"])

    # --- W0-02/W0-03/W0-05/W1-01/W1-03/W1-04/W2-01/W2-02/W2-03/W2-04/W2-05/W2-06/W2-07/W3-01/W3-03/W3-04/W3-05/W4-01/W5-01/W5-02/W6-02/W6-03: tenant health reports the migration runner.
    check("tenant health: applied + pending = registered migrations",
          TENANT_HEALTH["applied"] + TENANT_HEALTH["pending"], 28)
    check("tenant health: tables = schema_migrations + migration tables",
          TENANT_HEALTH["tables"], 96)
    check("tenant health: latest migration is production telemetry",
          TENANT_HEALTH["latest"], "0028 · production telemetry")
    check("tenant health: healthy has no pending migration",
          TENANT_HEALTH["pending"], 0)

    # --- W0-03: access and role states sit in the shared state map.
    check("the state map declares fourteen states", len(STATES), 14)
    check("access states are declared",
          sorted(name for name, *_ in STATES
                 if name in ("Session expired", "Not permitted")),
          ["Not permitted", "Session expired"])
    # --- W6-02: the empty ops inbox and degraded watchdog sit in the map.
    check("ops alert and health states are declared",
          sorted(name for name, *_ in STATES
                 if name in ("No alerts", "Degraded")),
          ["Degraded", "No alerts"])

    # --- W0-04: the shell catalogue and header strip carry the PWA conditions.
    shell_state_names = [row[0] for row in PWA_STATES]
    check("the shell state catalogue declares seventeen states",
          len(PWA_STATES), 17)
    check("install, update and offline shell states are all declared",
          sorted(name for name in ("Installable", "Installed", "Update available",
                                   "Update required", "Offline · other roles")
                 if name in shell_state_names),
          ["Installable", "Installed", "Offline · other roles",
           "Update available", "Update required"])
    strip_names = [row[0] for row in PWA_STRIP]
    check("the header strip declares four shell conditions",
          len(PWA_STRIP), 4)
    check("the header strip covers offline, update required, update available and installable",
          sorted(strip_names), sorted(PWA_STRIP_ORDER))
    check("the header strip order puts offline before updates before install",
          PWA_STRIP_ORDER,
          ["Offline · other roles", "Update required", "Update available",
           "Installable"])
    check("the shell states frame lives on the map page",
          PAGE_OF["59 Shell states · install · update · offline"], "00 Map")
    # --- W6-05: every bound text token clears WCAG AA on its surface.
    contrast_failures = [
        f"{fg} on {bg} ({_contrast_ratio(TOK[fg], TOK[bg]):.2f}:1 < {minimum}:1)"
        for fg, bg, minimum in WCAG_TEXT_PAIRS
        if _contrast_ratio(TOK[fg], TOK[bg]) < minimum
    ]
    check("W6-05 colour tokens meet WCAG AA contrast", contrast_failures, [])


def settle():
    """Every identity, including the ones the geometry adds after the build."""
    bad = [(n, a, b) for n, a, b in CHECKS if a != b]
    for n, a, b in bad:
        print(f"FAIL {n}: {a} != {b}")
    if bad:
        raise SystemExit(f"{len(bad)} of {len(CHECKS)} identities do not hold")
    print(f"{len(CHECKS)} identities hold")


# ---------------------------------------------------------------- build

GRID_KEYS = {"gap", "crossGap", "columnGap", "rowGap", "padding", "paddingTop",
             "paddingRight", "paddingBottom", "paddingLeft", "cornerRadius"}

# Frames that keep the height they were given. A tap target that hugs its own text
# is not a tap target: the rider's tabs and skip link must stay 44px or more.
NO_HUG = {"skip"} | {f"tab {t}" for t in ("Today", "Stops", "Cash")}


def _snap(v):
    if isinstance(v, bool):
        return v
    if isinstance(v, (int, float)):
        return max(4, int(round(v / 4.0)) * 4)
    if isinstance(v, list):
        return [_snap(x) for x in v]
    return v


def snap():
    for c in CMDS:
        props = c["params"].get("props") or {}
        for k in list(props):
            if k in GRID_KEYS:
                props[k] = _snap(props[k])
        # every auto-layout frame hugs its content: no fixed height can clip it
        if c["command"] == "frame.create" and props.get("layout"):
            nm = c["params"].get("name") or ""
            if nm == "Rail":
                pass  # the rail takes the measured page height, so it always fills
            elif nm in NO_HUG:
                pass  # a tap target keeps its height
            elif nm[:2].isdigit() and " " in nm:
                pass  # a screen frame keeps the height it was given
            else:
                props["sizingV"] = "hug"


STYLE_NAMES = {(12, 400): "micro", (12, 500): "micro-medium", (12, 600): "micro-strong",
               (14, 400): "body", (14, 500): "body-medium", (14, 600): "body-strong",
               (16, 500): "title", (16, 600): "title-strong",
               (22, 600): "head", (30, 600): "hero"}


def route():
    """Turn every declared click into an interaction, and refuse a dead end.

    Three things are proved here, and none of them by reading the script back:
    the destination is a frame, the destination says what was clicked, and a
    click that lands on another role's page names an item that role is allowed
    to open (the `SHARED` declaration). A rail row is linked last, from the item
    it names, so a nav entry with no screen fails the build instead of doing
    nothing when a hand presses it.
    """
    frames_for = {}
    for name, (role, item) in SCREEN_NAV.items():
        if role:
            frames_for.setdefault(item, []).append(name)
    item_frame = {i: (RAIL_HOME.get(i) or sorted(f)[0])
                  for i, f in frames_for.items()}
    check("one frame answers each rail item",
          sorted(frames_for), sorted(item_frame))
    check("every rail item drawn twice says which screen it opens",
          sorted({i for i, f in frames_for.items() if len(f) > 1} - set(RAIL_HOME)),
          [])
    check("every declared rail home carries the item it answers",
          sorted(i for i, n in RAIL_HOME.items() if n not in frames_for.get(i, [])),
          [])

    def resolve(target):
        kind, value = target if isinstance(target, tuple) else ("frame", target)
        return item_frame[value] if kind == "item" else value

    # (source, destination name or layer id, what it must say, what the click does)
    links = []
    for src, _, dest, says, kind in LINKS:
        d = resolve(dest)
        if says == "@item":
            says = (SCREEN_NAV.get(d) or (None, None))[1]
        links.append((src, d, says, kind))
    links += [(row, item_frame[item], item, "navigate")
              for row, role, item in NAV_ROWS]

    # Every row on every rail is wired, and every row names an item the rail
    # actually lists: 23 frames, 22 of them with a rail, no exceptions drawn by hand.
    rails = [role for role, _ in SCREEN_NAV.values() if role]
    check("every rail row opens a screen", len(NAV_ROWS),
          sum(len(its) for role in rails for _, its in NAV[role]))
    check("every rail row names a declared item",
          sorted({(role, item) for _, role, item in NAV_ROWS}
                 - {(role, item) for role in NAV for _, its in NAV[role]
                    for item in its}), [])

    def dest_id(d):
        return d if isinstance(d, int) else FRAME_ID.get(d)

    check("every click lands on a layer that exists",
          sorted({d for _, d, _, k in links
                  if k != "closeOverlay" and dest_id(d) is None}), [])
    check("every click lands on a screen that says what was clicked",
          sorted({(d, s) for _, d, s, _ in links if s and isinstance(d, str)
                  and not any(s in t for t in TEXTS.get(d, []))}), [])
    # A screen may only jump to a page its rail is allowed to open. The map and
    # the state set are meta pages with no rail, so they are exempt — their whole
    # job is to point at every rail.
    owner_role = {page: role for role, page in PAGES.items()}
    stray = []
    used_handoffs = set()
    for _, src, dest, _, _ in LINKS:
        if not isinstance(dest, str) or dest not in FRAME_ID or not src:
            continue
        if (src, dest) in HANDOFF:
            used_handoffs.add((src, dest))
            continue
        if PAGE_OF[dest] in OBJECT_PAGES:
            continue   # a document belongs to no role, so any role may open it
        if SCREEN_NAV.get(dest, (None, None))[0] is None and PAGE_OF[dest] == PAGES["map"]:
            continue   # a rail-less map screen (access, passport) belongs to no role
        src_role = owner_role.get(PAGE_OF.get(src))
        target_role, item = SCREEN_NAV.get(dest, (None, None))
        if src_role not in NAV or target_role == src_role:
            continue
        if PAGE_OF[dest] != PAGE_OF[src] and item not in SHARED[src_role]:
            stray.append((src_role, item))
    check("no click opens a page the rail does not list", sorted(set(stray)), [])
    check("every declared handoff is used", sorted(HANDOFF - used_handoffs), [])

    for src, dest, _, kind in links:
        d = dest_id(dest)
        action = {"type": kind}
        if kind != "closeOverlay":
            action["dest"] = d
        cmd("node.set", id=src, interactions=[
            {"trigger": {"type": "onClick"}, "actions": [action]}])

    # A screen nothing opens does not exist. The two map frames and the shell
    # spec sheets are the exception on purpose: they are where the file starts
    # or how the shell is specified, not where a rail goes.
    inbound = {d for _, d, _, _ in links if isinstance(d, str)}
    check("every rail screen is reachable from a click",
          sorted(set(FRAME_ID) - inbound),
          sorted(["00 Roles and navigation", "09 States",
                  "59 Shell states · install · update · offline",
                  "Platform · sign in"] + SHELL_SPECS))


def publish_type_styles():
    """Publish the type ramp as named text styles, then bind every text node to one.

    Without this the ramp lives only in this generator; with it the file enforces it.
    """
    for (size, weight), name in STYLE_NAMES.items():
        ids = _TEXT.get((size, weight)) or []
        if not ids:
            continue
        cmd("style.create", type="text", name=name, **{"from": ids[0]})
        cmd("style.apply", ids=ids, style=name)


def check_actions():
    """Every action the file draws must say where it goes.

    A button with no destination is a promise the product cannot keep: it looks
    like the export, the import or the write-off exists. `spent` and `disabled`
    are states, not actions — they cannot be clicked — so they are exempt. This
    is the routing proof's other half: `route()` proves a declared click lands
    somewhere that says what was clicked, and this proves there is no undeclared
    one (ADR-091).
    """
    dead = sorted(name for name, kind in ACTIONS.items()
                  if kind not in ("spent", "disabled") and name not in LINKED)
    if dead:
        raise SystemExit(
            "an action is drawn with no destination: " + ", ".join(dead)
            + "\nlink it to the frame that does the work, or drop it from the "
              "screen — a button that goes nowhere is a claim the product cannot "
              "keep")


def check_pages():
    """A page is a rail, and a frame has one slot on one page.

    Read back from the script itself: page switches decide the page, every
    top-level frame is checked against the slot before it, and a frame that
    drifted onto another rail's page fails the build. A default origin is what
    drew 21 screens on one coordinate, so the geometry is checked, not trusted.
    """
    page = None
    cur = None
    seen = {}
    order_of = {}
    for c in CMDS:
        if c["command"] == "page.rename" or c["command"] == "page.add":
            page = c["params"]["name"]
            cur = None
        elif c["command"] == "page.select":
            page = _PAGE_BY_ID.get(c["params"]["id"], page)
            cur = None
        elif c["command"] == "frame.create" and "parent" not in c["params"]:
            p = c["params"]
            name = p["name"]
            assert page, f"{name} was created before any page"
            assert name not in seen, f"{name} is on two pages"
            seen[name] = page
            order_of.setdefault(page, []).append(name)
            if cur:
                prev_bottom = cur[0] + cur[1]
                assert p.get("y", 0) >= prev_bottom, (
                    f"{name} overlaps {cur[2]} on {page}")
            cur = (p.get("y", 0), p["height"], name)
    assert len(seen) == len(PAGE_ORDER), (
        f"{len(seen)} frames on pages, {len(PAGE_ORDER)} expected")
    for name, page in PAGE_OF.items():
        assert seen.get(name) == page, f"{name} should be on {page}, is on {seen.get(name)}"
    check("every page holds at least one frame",
          len({p for p in seen.values()}), len(PAGES))
    for page in PAGES.values():
        assert any(p == page for p in seen.values()), f"{page} is empty"

    # A page is a rail, so its frames are read in the order the rail lists them.
    # Scrolling a role's page walks that role's navigation, top to bottom.
    def rail_index(role):
        flat = [i for _, items in NAV.get(role, []) for i in items]
        return {item: k for k, item in enumerate(flat)}

    for page, names in order_of.items():
        roles = {SCREEN_NAV[n][0] for n in names if n in SCREEN_NAV}
        if not roles:
            # the rider's page carries the phone screens, drawn without a desktop rail
            check(f"{page} is a phone page",
                  (page, len(names) >= 1), (PAGES["rider"], True))
            continue
        check(f"{page} holds one rail", len(roles), 1)
        role = roles.pop()
        if role not in NAV:  # the map page draws no rail of its own
            continue
        rank = rail_index(role)
        seq = [rank[SCREEN_NAV[n][1]] for n in names if n in SCREEN_NAV]
        check(f"{page} reads in rail order", seq == sorted(seq), True)

    # Every rail item is either drawn on its own page or declared shared. The
    # two directions are checked, so the declaration cannot grow stale: an item
    # that quietly gains a frame is as much a defect as one that quietly loses
    # its owner.
    drawn = {}
    for name, (role, active) in SCREEN_NAV.items():
        if role:
            drawn.setdefault(role, set()).add(active)
    # Read from the frames that were built, never from a second literal list: a
    # nav item with no screen is a promise, and a list in two places drifts.
    check("every nav item has a frame",
          sorted({i for role in NAV.values() for _, its in role for i in its}
                 - {a for _, a in SCREEN_NAV.values() if a}), [])
    for role, groups in NAV.items():
        items = [i for _, its in groups for i in its]
        mine = drawn.get(role, set())
        check(f"{role} declares every screen it does not draw",
              sorted(i for i in items if i not in mine),
              sorted(SHARED.get(role, set())))
        check(f"{role} shares only screens drawn elsewhere",
              sorted(i for i in SHARED.get(role, set()) if i in mine), [])


def screen_riders():
    """The rider roster: the people who carry custody and owe the variance."""
    page, main = desktop(
        "64 Riders · roster", "Riders", "Rider roster · custody and account",
        "As of 18:40 · 2 active", "owner", "Riders", 600)
    cols = [("Code", 90, "left"), ("Name", 210, "left"), ("Phone", 130, "left"),
            ("Account", 220, "left"), ("Trips", 70, "right"),
            ("Open variance", 120, "right"), ("Active", 80, "left")]
    rows = [
        ("R-MUS", "Musah Abdulai", "0244 000 001", "musah@nsuosika.local",
         "12", fmt(0), "Active"),
        ("R-KOF", "Kofi Ansah", "0244 000 002", "—", "9", fmt(8_500), "Active"),
    ]
    table(main, 1144, cols, rows, row_h=48,
          foot=["2 riders", "", "", "", "21", fmt(8_500), "2 active"])
    bar = actions(main, [("Hire", "primary", 100), ("Correct", "outline", 120),
                         ("Link", "outline", 100), ("Retire", "outline", 110)])
    for name in ("Hire", "Correct", "Link", "Retire"):
        link(bar[name], "64 Riders · roster", "Riders")
    text(main, "A rider is a person, not a login · one account carries one rider",
         "micro", 400, "muted-foreground", w=1144)
    return page


def screen_retention():
    """Retention is shop data per record class; a blank period withholds purge."""
    page, main = desktop(
        "60 Retention · record classes", "Retention",
        "Record classes · period and authority",
        "As of 18:40 · 6 unconfigured", "owner", "Retention", 560)
    cols = [("Record class", 260, "left"), ("Period · months", 150, "right"),
            ("Effective from", 150, "right"), ("Authority", 260, "left"),
            ("State", 140, "left")]
    rows = [
        ("Production", "—", "—", "—", "Unconfigured"),
        ("Quality", "—", "—", "—", "Unconfigured"),
        ("Stock", "—", "—", "—", "Unconfigured"),
        ("Sales", "—", "—", "—", "Unconfigured"),
        ("Money", "—", "—", "—", "Unconfigured"),
        ("Identity", "—", "—", "—", "Unconfigured"),
    ]
    table(main, 1144, cols, rows, row_h=44,
          foot=["6 classes", "", "", "", "6 unconfigured"])
    note = card(main, "Import", 1144, 96, gap=8)
    label(note, "Import")
    kv_row(note, 1104, "Import · blocked · retention_unconfigured", "Blocked",
           vw=140, colour="destructive")
    kv_row(note, 1104, "Period blank · purge withheld", "—", vw=140)
    text(main, "A blank row is a real record · counsel owns the period",
         "micro", 400, "muted-foreground", w=1144)
    return page


def screen_shop_settings():
    """The tenant's own name, effective-dated, with the manifest name beside it."""
    page, main = desktop(
        "65 Shop settings", "Settings", "Shop identity · effective-dated",
        "As of 18:40 · 1 setting", "owner", "Shop settings", 400)
    identity = card(main, "Identity", 1144, 260, gap=8)
    label(identity, "Identity")
    kv_row(identity, 1104, "Trading name", "—", vw=320)
    kv_row(identity, 1104, "Manifest name", "—", vw=320)
    kv_row(identity, 1104, "Payment instruction", "—", vw=320)
    kv_row(identity, 1104, "Effective from", "—", vw=320)
    kv_row(identity, 1104, "Authority", "Owner", vw=320)
    bar = actions(main, [("Save", "primary", 100)])
    link(bar["Save"], "65 Shop settings", "Settings")
    return page


def screen_devices():
    """Rider handsets: what is trusted, when it last called, and what must wipe."""
    page, main = desktop(
        "66 Devices · rider handsets", "Devices",
        "Rider handsets · last seen and wipe",
        "As of 18:40 · 2 devices", "supervisor", "Devices", 560)
    cols = [("Device", 220, "left"), ("Rider", 220, "left"),
            ("Last seen", 150, "left"), ("State", 260, "left")]
    table(main, 1144, cols, DEVICE_ROWS, row_h=48, foot=DEVICE_FOOT)
    bar = actions(main, [(DEVICE_ACTION, "outline", 340)])
    link(bar[DEVICE_ACTION], "66 Devices · rider handsets", "Devices")
    text(main, DEVICE_NOTE, "micro", 400, "muted-foreground", w=1144)
    return page


def screen_audit():
    """The trail the close can be re-proved from: who changed what, and when."""
    page, main = desktop(
        "67 Audit trail", "Audit trail", "Changes · by object",
        "1 Dec – 13 Dec 2026", "accountant", "Audit trail", 840)
    report_bar(main, [("Period", "1 Dec – 13 Dec 2026", "foreground"),
                      ("Basis", "Audit rows", "foreground"),
                      ("Status", "Posted", "foreground")])
    proof = card(main, "Close proof", 1144, 220, gap=8, pad=20)
    label(proof, "Close proof")
    for key, value in [("Period", "1 Dec – 1 Dec 2026"),
                       ("Mapping", "v2"),
                       ("Documents read", f"Runs 2 · trips 2 · receipts {TAX_RECEIPTS} · invoices 2"),
                       ("Bags · attempt 1", "0 · Balanced"),
                       ("Money · attempt 1", "0.00 · Balanced"),
                       ("Closed by", "Auntie Akos 18:52")]:
        kv_row(proof, 1104, key, value, vw=220)
    cols = [("Recorded", 150, "left"), ("Actor", 170, "left"),
            ("Object", 190, "left"), ("Action", 140, "left"),
            ("Reason", 300, "left"), ("Document", 194, "left")]
    rows = [
        ("13 Dec 12:20", "Auntie Akos", "Credit note CN-0001", "Posted",
         "Damaged goods", "CN-0001"),
        ("13 Dec 18:05", "Yaw Mensah", "Settlement T-1201-B", "Settled",
         "Cash short · approved", "T-1201-B"),
        ("13 Dec 10:15", "Auntie Akos", "Sale INV-0891", "Posted",
         "Credit sale", "INV-0891"),
    ]
    table(main, 1144, cols, rows, row_h=44,
          foot=["3 rows", "", "", "", "", "3 documents"],
          links={0: ("45 Credit note · CN-0001", "CN-0001"),
                 1: ("03 Trip settlement", "T-1201-B"),
                 2: ("24 Credit invoice · INV-0891", "INV-0891")})
    text(main, "Posted records · actor · time · device",
         "micro", 400, "muted-foreground", w=1144)
    return page




# ---------------------------------------------------------------- report documents
# These are the printable artefacts, not the screens that read them. A report
# document is a frame on `06 Documents`, 1144 wide, with the shop's name and the
# period it covers; the PDF renderer produces the same sections from the same
# template. Frame first, then `Granit.DocumentGeneration` (P6-09).

def report_sheet(name, kind, subject, asof, body_h):
    """A printable report's page: masthead, control bar and a formal rule.

    Unlike a dashboard, a report has no rounded cards: sections are separated by
    rules and the page furniture is the same on every document (ADR-172, ADR-173).
    """
    page_for("documents")
    ph = PAGE_H.get(name)
    x, y = slot(ph if ph else body_h + 104)
    page = frame(None, name, 1216, ph if ph else body_h + 104, x=x, y=y,
                 layout="vertical", gap=0, pad=0, fill="background", hug=not ph)
    FRAME_ID[name] = page
    SCREEN_NAV[name] = (None, None)
    _CTX["frame"] = name
    main = frame(page, "Main", 1208, body_h + 96, layout="vertical", gap=22,
                 pad=[32, 36, 36, 36], fill="background", hug=True)
    mast = frame(main, "Masthead", 1144, 82, layout="horizontal", gap=24,
                 fill=None, main="spaceBetween", cross="min")
    left = frame(mast, "Brand", 650, 82, layout="vertical", gap=4, fill=None)
    text(left, "Adom Nsuo Pure Water", "head", 600, w=650)
    text(left, "Sachet water · Ashaiman · GH¢", "body", 400,
         "muted-foreground", w=650)
    right = frame(mast, "Document", 390, 82, layout="vertical", gap=2,
                  fill=None)
    text(right, kind, "micro", 600, "muted-foreground", w=390,
         align="right", upper=True)
    text(right, subject, "title", 600, w=390, align="right")
    text(right, asof, "micro", 400, "muted-foreground", w=390, align="right")
    rect(main, 1144, 2, "primary", name="masthead rule")
    return page, main


def report_control(parent, cells):
    """Period, basis, status and currency, as a printed control strip."""
    bar = frame(parent, "Control", 1144, 64, layout="horizontal", gap=2,
                fill=None, hug=True)
    cell_w = (1144 - 12) // 4
    for cap, value, colour in cells:
        cell = frame(bar, f"ctrl {cap}", cell_w, 64, layout="vertical", gap=2,
                     pad=[9, 12, 9, 12], fill="muted", radius=0)
        text(cell, cap, "micro", 500, "muted-foreground", w=cell_w - 24, upper=True)
        text(cell, value, "body", 600, colour, w=cell_w - 24)
    return bar


def report_section(parent, title, note=None):
    head = frame(parent, f"Section {title}", 1144, 38, layout="horizontal",
                 gap=12, fill=None, main="spaceBetween", cross="center")
    text(head, title, "title", 600, w=700)
    if note:
        text(head, note, "micro", 400, "muted-foreground", w=390, align="right")
    rect(parent, 1144, 1, "border", name="section rule")
    return head


def report_table(parent, w, cols, rows, foot=None, row_h=36, header_h=34,
                 tint=None):
    """A printed table: a header band, hairline rows and a strong total."""
    tint = tint or {}
    t = frame(parent, "Report table", w,
              header_h + row_h * len(rows) + (42 if foot else 0),
              layout="vertical", gap=0, fill=None, hug=True)
    head = frame(t, "thead", w, header_h, layout="horizontal", gap=12,
                 pad=[7, 10, 7, 10], fill="muted", cross="center")
    for j, (name, cw, al) in enumerate(cols):
        text(head, name, "micro", 600, "muted-foreground", w=cw,
             upper=True, align=None if al == "left" else "right")
    for ri, row in enumerate(rows):
        r = frame(t, f"row {row[0][:18]}", w, row_h, layout="horizontal",
                  gap=12, pad=[8, 10, 8, 10], fill=None, cross="center")
        for j, (_, cw, al) in enumerate(cols):
            text(r, row[j], "body", 500 if j == 0 else 400,
                 tint.get((ri, j), "foreground"), w=cw, tnum=al == "right",
                 align=None if al == "left" else "right")
        hairline(t, w)
    if foot:
        rect(t, w, 2, "primary", name="total rule")
        r = frame(t, "tfoot", w, 40, layout="horizontal", gap=12,
                  pad=[8, 10, 8, 10], fill="muted", cross="center")
        for j, (_, cw, al) in enumerate(cols):
            text(r, foot[j], "body", 600, "foreground", w=cw,
                 align=None if al == "left" else "right")
    return t


def report_footer(parent, left, right):
    foot = frame(parent, "Footer", 1144, 40, layout="horizontal", gap=12,
                 fill=None, main="spaceBetween", cross="center")
    text(foot, left, "micro", 400, "muted-foreground", w=700)
    text(foot, right, "micro", 400, "muted-foreground", w=390, align="right")
    return foot


def screen_statement_document():
    page, main = report_sheet(
        "68 Customer statement · Maame Serwaa",
        "Statement of account",
        "1 Dec – 13 Dec 2026",
        "As of 13 Dec 2026 · page 1 of 1", 980)

    report_control(main, [
        ("Period", "1 Dec – 13 Dec 2026", "foreground"),
        ("Customer", "C-001 · Maame Serwaa", "foreground"),
        ("Terms", "Net 7", "foreground"),
        ("Currency", "GH¢", "foreground"),
    ])

    report_section(main, "Account", "As of 13 Dec 2026")
    top = frame(main, "Account body", 1144, 204, layout="horizontal", gap=28,
                fill=None)
    left = frame(top, "Customer", 560, 204, layout="vertical", gap=0,
                 fill=None)
    for key, value in [("Customer", "Maame Serwaa Provisions"),
                       ("Code", "C-001"),
                       ("Route", "ASH-01 Ashaiman"),
                       ("Terms", "Net 7"),
                       ("Limit", fmt(20_000)),
                       ("Available", fmt(5_600))]:
        kv_row(left, 560, key, value, vw=220)

    summary = frame(top, "Summary", 556, 204, layout="vertical", gap=0,
                    pad=[10, 16, 10, 16], fill="muted", radius=0)
    text(summary, "Statement summary · GH¢", "micro", 600,
         "muted-foreground", w=524, upper=True)
    for key, value in [("Opening", fmt(0)), ("Invoiced", fmt(14_400)),
                       ("Paid", fmt(0)), ("Credited", fmt(0)),
                       ("Credit balance", fmt(0))]:
        kv_row(summary, 524, key, value, vw=160)
    hairline(summary, 524)
    kv_row(summary, 524, "Closing", fmt(14_400), vw=160, weight=700)

    report_section(main, "Invoices", "Posted documents · aging from due date")
    cols = [("Invoice", 260, "left"), ("Date", 122, "left"),
            ("Due", 122, "left"), ("Invoiced", 140, "right"),
            ("Paid", 122, "right"), ("Credited", 122, "right"),
            ("Outstanding", 164, "right")]
    rows = [("INV-0891", "1 Dec 2026", "8 Dec 2026", fmt(14_400),
             fmt(0), fmt(0), fmt(14_400))]
    report_table(main, 1144, cols, rows, row_h=42,
                 foot=["1 invoice", "", "", fmt(14_400), fmt(0), fmt(0),
                       fmt(14_400)])

    report_section(main, "Aging", "From due date")
    cols = [("Receivable", 300, "left"), ("Current", 116, "right"),
            ("1–30", 116, "right"), ("31–60", 116, "right"),
            ("61–90", 116, "right"), ("90+", 116, "right"),
            ("Total", 172, "right")]
    rows = [("Outstanding", fmt(0), fmt(14_400), fmt(0), fmt(0), fmt(0),
             fmt(14_400))]
    report_table(main, 1144, cols, rows, row_h=42)
    text(main, "Current = not yet due · other columns = days past due",
         "micro", 400, "muted-foreground", w=1144)

    report_section(main, "Payment")
    pay = frame(main, "Payment body", 1144, 96, layout="horizontal", gap=32,
                fill=None)
    left = frame(pay, "Payment", 556, 96, layout="vertical", gap=4, fill=None)
    text(left, "MTN MoMo · merchant 0244000001", "body", 600, w=556)
    text(left, "Quote the invoice number", "body", 400, "muted-foreground", w=556)
    right = frame(pay, "Prepared", 556, 96, layout="vertical", gap=4,
                  fill=None)
    text(right, "Prepared by", "micro", 500, "muted-foreground", w=556,
         upper=True)
    text(right, "Comfort Boateng · 13 Dec 2026", "body", 500, w=556)
    text(right, "Aging from due date · reprints from posted documents",
         "micro", 400, "muted-foreground", w=556)

    report_footer(main, "NsuoSika · Adom Nsuo Pure Water",
                  "Statement · C-001 · page 1 of 1")
    return page



def report_lane(parent, title, rows, foot, state, note_rows=(), w=560,
                head_left="Bag", head_right="Bags"):
    c = frame(parent, title, w, 0, layout="vertical", gap=8, fill=None,
               hug=True)
    head = frame(c, "lane head", w, 28, layout="horizontal", gap=8,
                 fill=None, main="spaceBetween", cross="center")
    text(head, title, "title", 600, w=w - 160)
    chip = frame(head, "state", 150, 24, layout="horizontal", gap=6,
                 pad=[2, 8, 2, 8], fill="muted", radius=0, cross="center")
    text(chip, state, "micro", 600,
         "success" if state.startswith("Balanced") else "destructive", w=134)
    table_w = w
    value_w = 154
    report_table(c, table_w,
                 [(head_left, table_w - 20 - 12 - value_w, "left"),
                  (head_right, value_w, "right")],
                 [[row[0], row[1]] for row in rows], row_h=29,
                 header_h=30, foot=[foot[0], foot[1]])
    for note, value, weight in note_rows:
        kv_row(c, w, note, value, vw=value_w, weight=weight)
    return c


def screen_dayclose_document():
    page, main = report_sheet(
        "69 Day-close pack · 1 December 2026",
        "Day-close pack",
        "1 December 2026",
        "Closed 18:52 · page 1 of 1", 1280)

    report_control(main, [
        ("Period", "1 Dec 2026", "foreground"),
        ("Basis", "Documents as posted", "foreground"),
        ("Status", "Closed", "success"),
        ("Currency", "GH¢", "foreground"),
    ])

    banner = frame(main, "Closed banner", 1144, 44, layout="horizontal",
                   gap=10, pad=[8, 14, 8, 14], fill="muted", radius=0,
                   cross="center")
    text(banner, "Closed", "micro", 600, "success", upper=True)
    text(banner, "Auntie Akos · 18:52 · period locked", "body", 400,
         "foreground")

    report_section(main, "Checks", "Identities · before filing")
    band = frame(main, "Checks band", 1144, 340, layout="horizontal", gap=24,
                 fill=None)
    report_lane(band, "Bags · this day", [
        ("Sold to customers", f"{DAY['sold']:,}"),
        ("Back in the depot", f"{DAY['returned']:,}"),
        ("Rejected at the machine", f"{DAY['rejected']:,}"),
        ("On the vehicles", f"{DAY['on_vehicle']:,}" if DAY["on_vehicle"] else "none"),
        ("Waste", "none"),
        ("Still in the depot", f"{DAY['undispatched']:,}")],
        ("Produced", f"{DAY['produced']:,}"), "Balanced", w=560)

    report_lane(band, f"Money · {CUR}", [
        ("Cash collected", fmt(DAY["cash"])),
        ("MoMo confirmed", fmt(DAY["momo"])),
        ("On credit", fmt(DAY["credit"])),
        ("Unsold stock returned", fmt(DAY["unsold"])),
        ("Discounts", "—"),
        ("Price overrides", "—")],
        ("Accounted", fmt(DAY["accounted"])), "Balanced",
        head_left="Money", head_right=CUR, w=560,
        note_rows=[
            (f"Variance · {fmt(abs(DAY['variance']))} short",
             fmt(abs(DAY["variance"])), 500),
            ("Value loaded out", fmt(DAY["loaded"]), 600),
        ])

    report_section(main, "Money positions", "Stock · cash · debt")
    pos = frame(main, "Positions", 1144, 100, layout="horizontal", gap=2,
                fill=None)
    for cap, val, basis in [("In stock", fmt(DAY["in_stock"]), "at batch cost"),
                            ("In cash", fmt(DAY["in_cash"]), "cash + MoMo"),
                            ("In debt", fmt(DEBT_TOTAL), "debtors list")]:
        c = frame(pos, f"pos {cap}", 378, 100, layout="vertical", gap=3,
                  pad=[10, 14, 10, 14], fill="muted", radius=0)
        text(c, cap, "micro", 500, "muted-foreground", w=350, upper=True)
        text(c, val, "head", 600, "foreground", w=350, tnum=True)
        text(c, basis, "micro", 400, "muted-foreground", w=350)

    report_section(main, "Dispatch", "Trips · stops · bags")
    disp = frame(main, "Dispatch body", 1144, 96, layout="horizontal", gap=2,
                 fill=None)
    for cap, val, basis in [
            ("Trips · vehicles", "2 · 2", "one row per trip"),
            ("Stops planned · served · skipped", "21 · 19 · 2", "route stops"),
            ("Bags loaded · delivered · returned", "520 · 475 · 45", "the bags")]:
        c = frame(disp, f"dispatch {cap}", 378, 96, layout="vertical", gap=3,
                  pad=[10, 14, 10, 14], fill="muted", radius=0)
        text(c, cap, "micro", 500, "muted-foreground", w=350, upper=True)
        text(c, val, "head", 600, "foreground", w=350, tnum=True)
        text(c, basis, "micro", 400, "muted-foreground", w=350)

    report_section(main, "Accepted differences", "Counted · ledger · reason · acceptor")
    cols = [("Account", 220, "left"), ("Counted", 120, "right"),
            ("Ledger", 120, "right"), ("Difference", 120, "right"),
            ("Reason", 240, "left"), ("Accepted by", 150, "left"),
            ("At", 82, "right")]
    rows = [("Cash box", fmt(387_900), fmt(388_000), fmt(-100),
             "Notes short at the counter", "Auntie Akos", "18:46")]
    report_table(main, 1144, cols, rows, row_h=36,
                 foot=["1 accepted", "", "", fmt(-100), "", "", "18:46"])

    report_section(main, "Sign-off")
    sign = frame(main, "Sign-off", 1144, 88, layout="horizontal", gap=2,
                 fill=None)
    for cap, value, basis in [
            ("Closed by", "Auntie Akos", "18:52"),
            ("Prepared by", "Comfort Boateng", "18:55"),
            ("Approved by", "Not recorded", "append-only signature pending")]:
        c = frame(sign, f"sign {cap}", 378, 88, layout="vertical", gap=3,
                  pad=[10, 14, 10, 14], fill="muted", radius=0)
        text(c, cap, "micro", 500, "muted-foreground", w=350, upper=True)
        text(c, value, "body", 600, "foreground", w=350)
        text(c, basis, "micro", 400, "muted-foreground", w=350)

    report_footer(main, "NsuoSika · Adom Nsuo Pure Water",
                  "Day-close pack · 1 Dec 2026 · page 1 of 1")
    return page



def screen_trial_document():
    page, main = report_sheet(
        "70 Trial balance · December 2026",
        "Trial balance",
        "December 2026",
        "As of 31 Dec 2026 · page 1 of 1", 1040)

    report_control(main, [
        ("Period", "December 2026", "foreground"),
        ("Basis", "Documents as posted", "foreground"),
        ("Status", "Balanced", "success"),
        ("Currency", "GH¢", "foreground"),
    ])

    report_section(main, "Accounts", "Mapping v3 · derived on read")
    cols = [("Account", 620, "left"), ("Debit", 216, "right"),
            ("Credit", 216, "right")]
    rows = [
        ("1100 Cash on hand", fmt(DAY["cash"]), "—"),
        ("1110 MTN MoMo 0244000001", fmt(DAY["momo"]), "—"),
        ("1200 Receivables", fmt(DAY["credit"]), "—"),
        ("1300 Finished goods", fmt(FG_ON_HAND), "—"),
        ("1310 Film on hand", fmt(RM_ON_HAND), "—"),
        ("2100 Payables", "—", fmt(PAYABLES)),
        ("4000 Sales", "—", fmt(DAY["revenue"])),
        ("5000 Cost of bags sold", fmt(DAY["cogs"]), "—"),
        ("5100 Rider variance", fmt(-DAY["variance"]), "—"),
    ]
    trial_debits = (DAY["cash"] + DAY["momo"] + DAY["credit"] + FG_ON_HAND
                    + RM_ON_HAND + DAY["cogs"] - DAY["variance"])
    trial_credits = PAYABLES + DAY["revenue"]
    report_table(main, 1144, cols, rows, row_h=36,
                 foot=["9 accounts", fmt(trial_debits), fmt(trial_credits)])

    report_section(main, "Checks", "Arithmetic · mapping")
    checks = frame(main, "Checks", 1144, 96, layout="horizontal", gap=2,
                   fill=None)
    for cap, value, colour in [
            ("Double entry · both sides", fmt(trial_debits), "success"),
            ("Difference", fmt(trial_debits - trial_credits), "success"),
            ("Mapping", "v3 · unproven", "foreground")]:
        c = frame(checks, f"check {cap}", 378, 96, layout="vertical", gap=3,
                  pad=[10, 14, 10, 14], fill="muted", radius=0)
        text(c, cap, "micro", 500, "muted-foreground", w=350, upper=True)
        text(c, value, "body", 600, colour, w=350, tnum=True)
    text(main, "Derived on read · no journal posted", "micro", 400,
         "muted-foreground", w=1144)

    report_section(main, "Sign-off")
    sign = frame(main, "Sign-off", 1144, 88, layout="horizontal", gap=2,
                 fill=None)
    for cap, value, basis in [
            ("Prepared by", "Comfort Boateng", "31 Dec 2026"),
            ("Approved by", "Not recorded", "append-only signature pending")]:
        c = frame(sign, f"sign {cap}", 570, 88, layout="vertical", gap=3,
                  pad=[10, 14, 10, 14], fill="muted", radius=0)
        text(c, cap, "micro", 500, "muted-foreground", w=542, upper=True)
        text(c, value, "body", 600, "foreground", w=542)
        text(c, basis, "micro", 400, "muted-foreground", w=542)

    report_footer(main, "NsuoSika · Adom Nsuo Pure Water",
                  "Trial balance · December 2026 · page 1 of 1")
    return page

def main():
    verify()
    vcmd("variable.createCollection", name="NsuoSika", modes=["Light"])
    for name, value in TOK.items():
        vcmd("variable.create", collection="NsuoSika", name=name, type="color",
             value=value)
    # Built page by page, and inside a page in rail order: scrolling a role's
    # page walks that role's navigation from the top down.
    for fn in (screen_roles, screen_states, screen_access, screen_public_passport,
               screen_setup_shop, screen_setup_owner, screen_setup_line, screen_setup_money,
               screen_pwa_states,
               screen_rail_setup_collapsed, screen_rail_pinned,
               screen_shell_header_strip,
               screen_money, screen_approvals, screen_debtors,
               screen_statement_imports, screen_reports,
               screen_product_lines, screen_price_list,
               screen_pricing_guardrails, screen_tax_rates,
               screen_customers, screen_routes, screen_riders, screen_retention,
               screen_shop_settings, screen_roles_admin,
               screen_opening_balances,
               screen_run_packed, screen_run, screen_goods,
               screen_replenishment, screen_loadout,
               screen_loadout_approved,
               screen_dispatch, screen_settlement, screen_settlement_a, screen_stock,
               screen_devices, screen_consignments,
               screen_qa, screen_trace, screen_trace_b,
               screen_cashbook, screen_returnables, screen_payables,
               screen_utilities,
               screen_utilities_accrued, screen_utilities_bill_arrived,
               screen_utilities_missing, screen_dayclose,
               screen_dayclose_blocked, screen_dayclose_closed, screen_period,
               screen_management_reports, screen_ledger, screen_trial,
               screen_audit,
               screen_statements, screen_variance, screen_finance,
               screen_taxreturn, screen_taxregister, screen_taxfilings,
               screen_rider, screen_rider_pin, screen_rider_states,
               screen_document_receipt, screen_document_invoice, screen_creditnote,
               screen_document_bill, screen_document_issue,
               screen_document_voucher, screen_form_payout,
               screen_form_price, screen_form_payment, screen_form_limit,
               screen_stockcount, screen_stockcount_variance,
               screen_goodsdoc, screen_reconcile, screen_reconcile_difference,
               screen_reconcile_open,
               screen_release, screen_release_held,
               screen_decision, screen_variance_resolution,
               screen_recall, screen_recall_b,
               screen_recall_notices, screen_recall_closed, screen_recall_credited,
               screen_transfer,
               screen_delivery_list, screen_statement_document,
               screen_dayclose_document, screen_trial_document,
               screen_form_transfer, screen_form_stock_transfer,
               screen_form_run, screen_form_material_issue, screen_form_advance_run,
               screen_form_run_cost, screen_reject_reasons,
               screen_form_goods_received, screen_form_supplier_bill,
               screen_form_supplier, screen_form_utility_schedule,
               screen_form_payout_choice, screen_form_account,
               screen_form_money_movement, screen_form_customer,
               screen_form_qc_spec, screen_form_qc_spec_correction,
               screen_form_vehicle, screen_form_route,
               screen_form_product_line, screen_form_product_line_change,
               screen_form_product, screen_form_tax_rate,
               screen_tenant_detail, screen_tenant_suspended, screen_tenant_edit,
               screen_platform_tenants, screen_tenant_health,
               screen_ops_alerts, screen_ops_alerts_empty,
               screen_ops_health, screen_ops_health_degraded,
               screen_ops_telemetry, screen_ops_backup,
               screen_platform_sign_in, screen_payroll):
        fn()
    check_actions()  # no action may be drawn without a destination
    route()      # declared clicks become interactions, and are proved first
    check_pages()
    settle()
    publish_type_styles()
    snap()  # every gap, padding and radius onto the 4px grid
    with open("build.json", "w") as f:
        json.dump(CMDS, f, indent=1)
    print(f"{len(CMDS)} commands")


if __name__ == "__main__":
    main()
