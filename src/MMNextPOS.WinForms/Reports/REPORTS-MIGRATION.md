# Reports Migration — Template Engine Design

DevExpress XtraReports (129 file, Reports folder တစ်ခုလုံး 142 file / 28,911 LOC) ကို
free/native template engine နဲ့ အစားထိုးဖို့ design နဲ့ ပထမအဆင့် (barcode labels)
အကောင်အထည်ဖော်မှု မှတ်တမ်း။ 2026-12-22.

## 1. လက်ရှိ Reports စာရင်း (အမျိုးအစားအလိုက်)

| အမျိုးအစား | File | LOC | မှတ်ချက် |
|---|---:|---:|---|
| Summary/detail table (A4) | 93 | 20,389 | Header + XRTable rows + totals; PopulateAsync မှာ query/aggregation အစစ်ရှိ |
| Voucher A4/A5 | 10 | 2,154 | LiveSale/StockAdjust/Assembly/Return/Transfer × A4/A5 |
| Barcode label | 9 (+2 empty) | 1,625 | 30x20/40x30/50x30, 2-col/3-col/rotated/extended + generic |
| Voucher/slip (thermal) | 8 | 1,586 | Slip အမည်ပါ report များ |
| Invoice/receipt | 3 | 1,465 | SaleInvoice (524), PurchaseInvoice (526), SaleReceipt (415) — အကြီးဆုံး၊ Myanmar font သုံး |
| Ageing | 2 | 464 | Customer/SupplierAgeing |
| Statement | 2 | 503 | Customer/SupplierStatement |
| Infrastructure | 3 | 725 | BaseReport (348), ReportParameterForms (322), ReportMenuInitializer (55) |
| Empty placeholder (0 byte) | 12 | 0 | Barcode 2 ခု အပါအဝင် (အောက်မှာ ကြည့်ပါ) |
| **စုစုပေါင်း** | **142** | **28,911** | DevExpress တိုက်ရိုက်သုံးတာ 129 file |

Paper: A4 120 file, A5 5 file, Custom 3 file (ကျန်တာ BaseReport default A4).

### စစ်ဆေးတွေ့ရှိချက် (အရေးကြီး)

1. **Data binding လုံးဝ မရှိ** — Reports folder တစ်ခုလုံးမှာ `DataSource` /
   `ExpressionBindings` သုံးထားတာ 0 file။ Report တွေက PopulateAsync မှာ
   XRTable row တွေ လက်နဲ့ ဆောက်ပြီး label text တွေ တိုက်ရိုက် သတ်မှတ်တဲ့
   ပုံစံ။ ဆိုလိုတာက migration မှာ query/aggregation logic ကို ဒီအတိုင်း ယူပြီး
   row ဆောက်တဲ့ အပိုင်းပဲ template data အဖြစ် ပြောင်းရမယ်။
2. **Barcode report တွေက data လုံးဝ မပြဘူး** — `_products` load လုပ်ပေမယ့်
   label control တွေထဲ ဘယ်တော့မှ မထည့်ဘူး (OnBeforePrint က comment ပဲ ရှိ)။
   Detail band က အလွတ် တစ်ကြောင်းပဲ ထွက်တယ်။ ဒါကြောင့် barcode ကို
   အရင် ပြောင်းတာက regression risk အနည်းဆုံးနဲ့ bug fix ပါ ဖြစ်တယ်။
3. **Variant တွေက copy-paste** — ဥပမာ Barcode40x30 နဲ့ Barcode50x30 က
   နာမည်နဲ့ title ကလွဲရင် layout code အတူတူပဲ (197 mm အကျယ် cell တစ်ခု)။
   တကယ့် label အရွယ်အစား (40×30 mm) ကို မသုံးထားဘူး။ Template config
   တစ်ခုတည်းနဲ့ အားလုံး အစားထိုးနိုင်တယ်။
4. **Empty file 12 ခု** — Barcode30x20ThreeCol, Barcode40x20,
   MonthlyPurchaseTransaction, PurchaseBySupplier, StockAssemblyVoucherSlip,
   StockBalance, StockLedger, StockTransfer, StockTransferVoucherSlip,
   SubSaleDetailSlip, SubSaleDetailSlipSingleLine, SupplierAging.
   Class မရှိလို့ ဘယ်သူမှ သုံးလို့ မရဘူး; template engine နဲ့ ဖြည့်ရင်
   ဒါတွေပါ အသက်ဝင်လာမယ် (barcode 2 ခုကို ဒီ chunk မှာ ဖြည့်ပြီး)။
5. **Caller နည်းတယ်** — Reports အပြင်က သုံးတာ ReportsViewerForm
   (report code 7 ခုပဲ map လုပ်ထား), WinForms ReportService
   (GenerateReportAsync + dynamic fallback), OutstandingListPage
   (ReportPrintTool preview) ပဲ ရှိတယ်။ ကျန် report class အများစုက
   menu ကနေတောင် မခေါ်ရသေးဘူး။

## 2. Engine ရွေးချယ်မှု

### ရွေးတာ: Native PrintDocument drawing engine (ကိုယ်ပိုင် template model)

`Reports/Engine/` အောက်မှာ:

- `ReportDocument.cs` — `IReportDocument` (Title, PageSetup mm နဲ့, PageCount,
  DrawPage(Graphics mm unit)), `ReportPageSetup` (A4/A5/custom mm, landscape),
  `ReportPrintHost` (PrintPreviewDialog, PrintDialog, bitmap render).
- `Code128.cs` — Code 128 subset B encoder/renderer ကိုယ်တိုင်ရေး
  (checksum, quiet zone အပါ); XRBarCode အစားထိုး။
- `LabelSheet.cs` — ပထမ template: `LabelTemplate` (label mm, columns,
  show price/sku, landscape) + `LabelSheetDocument` (A4 sheet pagination).
- `BarcodeLabelReportBase.cs` — data loading + preview/print; concrete
  barcode report တစ်ခုချင်းက template တန်ဖိုး တစ်ခုပဲ (~19 LOC).

Template = data/config, report class = query + template ရွေးတာ။ Layout code က
အမျိုးအစားတစ်ခုအတွက် တစ်ခါပဲ ရေးရတယ်။

### ဘာကြောင့် ဒီနည်းလဲ

- **အတိုင်းအတာ တိကျမှု** — label stock (30×20/40×30 mm) နဲ့ thermal slip
  (80 mm) က mm တိကျမှု လိုတယ်။ Graphics mm unit + custom PaperSize နဲ့
  printer driver ကို တိုက်ရိုက် ပြောနိုင်တယ်; hard-margin offset ကို host က
  ပြန်ညှိပေးတယ်။
- **Dependency/license သုည** — System.Drawing.Printing က WinForms ထဲ
  ပါပြီးသား။ NuGet package အသစ် မလို၊ offline restore ပြဿနာ မရှိ၊
  SaaS အဖြစ် ရောင်းရင်လည်း license ကန့်သတ်ချက် မရှိ။
- **Myanmar font** — ရှိပြီးသား FontHelper (Pyidaungsu PrivateFontCollection)
  ကို GDI+ နဲ့ တိုက်ရိုက် သုံးနိုင်တယ်။
- **Preview/print လမ်းကြောင်း တစ်ခု** — တူညီတဲ့ DrawPage က preview,
  physical printer, bitmap (test/thumbnail) သုံးမျိုးလုံး ထွက်တယ်။

### ပယ်ချတဲ့ ရွေးချယ်မှုများ

| ရွေးချယ်မှု | ပယ်ရတဲ့ အကြောင်းရင်း |
|---|---|
| HTML template + WebView2 print | WebView2 ရှိပြီးသားပေမယ့် browser print က scaling/header-footer/@page pagination မတိကျ; label alignment နဲ့ thermal continuous paper မှာ အားနည်း; print API က async နဲ့ dialog ထိန်းရခက်။ On-screen preview အတွက် နောက်မှ ထပ်ထည့်နိုင်တယ် (model တူတူပဲ)။ |
| QuestPDF | MIT ဆိုပေမယ့် revenue အလိုက် license tier ရှိတယ် — SaaS ရည်မှန်းချက်နဲ့ စစ်ရမယ့် အချက်; PDF-first ဖြစ်လို့ label/thermal printer တိုက်ရိုက် print အတွက် မသင့်တော်။ |
| FastReport OSS | Designer + report file format အလေးချိန် ကြီးတယ်; လက်ရှိ report တွေက designer file မဟုတ်ဘဲ code ဖြစ်နေလို့ အကျိုး နည်းတယ်။ |
| ZXing.Net (barcode သီးသန့်) | Apache-2.0 နဲ့ ကောင်းပေမယ့် Code128 subset B က စာကြောင်း ~150 နဲ့ ပြီးတယ်; package မထည့်ရင် restore/build ပို ရိုးရှင်းတယ်။ QR လိုလာရင် ZXing ပြန်စဉ်းစားနိုင်တယ်။ |

### သိထားရမယ့် trade-off

- **PDF export** — ExportToPdf တိုက်ရိုက် မရှိတော့ဘူး။ လောလောဆယ်
  "Microsoft Print to PDF" printer ကနေ ထုတ်နိုင်တယ်။ လိုအပ်ရင်
  `IReportDocument` နောက်မှာ PDF writer (ဥပမာ PdfSharpCore MIT) ထည့်နိုင်တယ် —
  template တွေ ပြင်စရာ မလိုဘူး။
- **Excel export** — table template မှာ row data ရှိပြီးသားမို့ CSV/TSV export
  က လွယ်တယ်; .xlsx အစစ် လိုရင် နောက်မှ စဉ်းစားပါ။
- **GDI+ Myanmar shaping** — Pyidaungsu ကို FontHelper နဲ့ သုံးထားပေမယ့်
  Windows ပေါ်မှာ တကယ် print ထုတ်ပြီး ဗျည်း/သရပေါင်းစပ်မှု မှန်မမှန်
  စစ်ရမယ် (invoice/receipt migration မတိုင်ခင် အထူး စစ်ပါ)။

## 3. အမျိုးအစားအလိုက် template design (နောက်အဆင့်များ)

အခြေခံ model ကို ဒီလို တိုးချဲ့မယ် — block တစ်ခုချင်းက `IReportDocument`
အဖြစ် paginate လုပ်နိုင်ရမယ်:

1. **Summary table (93 file)** — `TableTemplate`: title, parameter line များ,
   column definition (header, width weight, alignment, format), row များ
   (string[] အဖြစ် format ပြီးသား), totals row, footer summary line များ။
   A4 portrait/landscape, header row က page တိုင်း ထပ်ပါ၊ page number footer။
   Report တစ်ခုချင်းရဲ့ PopulateAsync query ကို ထားပြီး XRTable row ဆောက်တဲ့
   အပိုင်းကို `rows.Add(new[] { ... })` နဲ့ အစားထိုးရုံပဲ။
   TableView variant တွေက column set မတူတဲ့ template ပဲ ဖြစ်သွားမယ်။
2. **Voucher A4/A5 (10) + slip (8)** — `VoucherTemplate`: company header,
   meta pair များ (voucher no/date/customer), line table, totals block,
   signature line။ PageSetup ပဲ ကွာတယ်: A4 / A5 / 80 mm thermal
   (အမြင့် = content အလိုက်; thermal အတွက် PageCount=1, paper height ကို
   content နဲ့ တွက်မယ်)။
3. **Invoice/receipt (3)** — VoucherTemplate ရဲ့ အထူး variant: Myanmar font,
   tax/discount breakdown, amount-in-words လိုရင် ထည့်မယ်။ အခက်ဆုံးမို့
   voucher template တည်ငြိမ်ပြီးမှ လုပ်ပါ။
4. **Ageing/statement (4)** — TableTemplate + bucket column များ
   (current/30/60/90+) + party အလိုက် subtotal row style။
5. **Barcode label (11)** — ပြီးပြီ (အောက်မှာ ကြည့်ပါ)။ Roll label printer
   အတွက် PageSetup ကို label row အရွယ် (ဥပမာ 100×30 mm) ပြောင်းရုံနဲ့
   ရအောင် design လုပ်ထားတယ်; လက်ရှိက A4 sheet preview/print။

Viewer/service ချိတ်ဆက်မှု: ReportsViewerForm ရဲ့ ReportTypeMap ကို
`Func<..., Task<IReportDocument>>` map အဖြစ် ပြောင်းပြီး DocumentViewer
အစား ReportPrintHost preview သုံးမယ် (barcode အတွက် ဒီ chunk မှာ
စံနမူနာ လုပ်ထားပြီး)။ WinForms ReportService.GenerateReportAsync က
PDF byte ပြန်ပေးတဲ့ contract ကို PDF writer ဆုံးဖြတ်ချက်နဲ့ အတူ ပြင်ရမယ်။

## 4. ပထမအဆင့် ပြီးစီးမှု — Barcode labels (ဒီ chunk)

- Engine 3 file (`Reports/Engine/ReportDocument.cs`, `Code128.cs`,
  `LabelSheet.cs`) + `BarcodeLabelReportBase.cs` အသစ်။
- Barcode report 11 file လုံး template တန်ဖိုး တစ်ခုစီ ဖြစ်သွားတယ်
  (empty ဖြစ်နေတဲ့ Barcode30x20ThreeCol, Barcode40x20 အပါအဝင်):
  30x20, 30x20 3-col, 30x20 3-col Nippon, 40x20, 40x30, 40x30 2-col,
  40x30 rotated (landscape), 40x30 extended (SKU+price), 50x30,
  50x30 2-col, generic BarcodeLabels (61×25.4 mm, 3-col, price)။
  တစ်ခုချင်း 168–251 LOC → 19 LOC။ DevExpress ကင်းစင်။
- Data တကယ် ထွက်တယ်: product name (Pyidaungsu bold), Code 128 barcode
  (Barcode ?? SKU ?? Id), human-readable code, SKU/price (template အလိုက်)။
  Price format `K {Price:N0}`။
- Print/preview: `BarcodeLabelReportBase.ShowPreview/Print` +
  ReportsViewerForm မှာ BARCODE_LABELS ကို native PrintPreviewDialog နဲ့
  ချိတ်ထားတယ်။ PopulateAsync signature တွေ (categoryId overload အပါ)
  အရင်အတိုင်း ထားတယ်။
- ပျောက်သွားတဲ့ API: `GenerateSummaryAsync`/`GenerateBarcodeLabelsAsync`
  (PDF byte) — caller မရှိဘူး; PDF လိုရင် Print to PDF သုံးပါ (အပေါ် trade-off)။
- Test: `tests/MMNextPOS.WinForms.Tests/BarcodeLabelEngineTests.cs`
  (Code128 module/checksum, pagination, bitmap render)။
- မှတ်ချက်: Nippon variant ရဲ့ မူလ layout က 3-col နဲ့ ထူးခြားချက် မတွေ့လို့
  template တူတူ ထားတယ်; တကယ့် stock အတိုင်းအတာ ကွာရင် template တန်ဖိုးပဲ
  ပြင်ပါ။ Label name ရှည်ရင် ellipsis နဲ့ ဖြတ်တယ် (wrap မလုပ်သေး)။

## 5. ကျန် migration effort ခန့်မှန်း

| အဆင့် | အလုပ် | ခန့်မှန်း (dev-day) |
|---|---|---:|
| TableTemplate engine + စံနမူနာ summary 2–3 ခု | pagination, totals, footer | 2–3 |
| Summary table 93 file | တစ်ခုချင်း query ထား၊ row အစားထိုး (~0.5–1.5 နာရီ/ခု) | 8–14 |
| VoucherTemplate + A4/A5 10 + slip 8 | thermal paper အပါ | 3–4 |
| Invoice/receipt 3 | Myanmar layout စစ်ဆေးမှု အပါ | 2–3 |
| Ageing/statement 4 | TableTemplate ပေါ် | 1–2 |
| Empty placeholder ကျန် 10 ခု ဖြည့်/ဖျက် ဆုံးဖြတ် | StockBalance/Ledger စသည် | 1–2 |
| Viewer/ReportService rewiring + PDF/Excel export ဆုံးဖြတ် | | 1–2 |
| BaseReport/ReportParameterForms ဖယ်၊ regression စစ် | | 1 |
| **စုစုပေါင်း ကျန်** | | **~19–31** |

Audit ရဲ့ မူလ ခန့်မှန်း (reports 10–18 dev-day) ထက် နည်းနည်း ပိုတယ် —
summary 93 file ကို တစ်ခုချင်း ထိရလို့ပါ။ ဒါပေမယ့် အများစုက ပုံစံတူ
scaffold တွေမို့ subagent တွေ အပြိုင် ခိုင်းရင် calendar အရ အများကြီး
မြန်မယ်။ အရင် လုပ်သင့်တဲ့ အစဉ်: TableTemplate → summary အသုံးများတာတွေ →
voucher/slip → ageing/statement → invoice/receipt နောက်ဆုံး။
NewSale/LiveSale နဲ့ ဆိုင်တဲ့ report (LiveSaleSlip/Voucher) တွေကို
manual test လုပ်နိုင်မှ ထိပါ။

## 6. ဒုတိယအဆင့် ပြီးစီးမှု — Summary tables (2026-12-22)

- Engine တိုး: `Reports/Engine/TableReport.cs` (`TableTemplate`,
  `TableColumn` width-weight/alignment, `TableRow` style
  Normal/Section/Subtotal/Total, `TableReportDocument` — A4
  portrait/landscape (column ၈+ ဆို landscape), header row page တိုင်း ထပ်,
  cell wrap, totals row + summary lines, page-number footer, CSV export
  UTF-8 BOM နဲ့) + `Reports/TableReportBase.cs` (BaseReport ရဲ့ service
  field/Format helper signature တွေ ထိန်းထားလို့ PopulateAsync query
  logic မပြောင်းဘဲ `AddRow`/`AddParameterLine`/`AddSummaryLine`/
  `SetTotalsRow` ပြောင်းရုံ)။
- **Summary/detail/ageing/statement report ၉၆ ခု** ပြောင်းပြီး
  (scripted transform + build review; query/aggregation logic အတိအကျ
  ထိန်းထား)။ `Generate*Async` byte contract က ExportToPdf အစား CSV
  byte ပြန်ပေးတယ်; PDF က print dialog က "Microsoft Print to PDF" နဲ့
  ရတယ်။ OutstandingReport မှာ Customer/Supplier section row ထည့်တယ်။
- Viewer ချိတ်ဆက်မှု: ReportsViewerForm မှာ summary-table report တွေ
  native print-preview, OutstandingListPage ageing report native preview။
  SaleReceipt က XtraReport အတိုင်း ကျန်သေးတယ်။
- Test: `TableReportEngineTests` (pagination/CSV/bitmap)။
- DevExpress file စုစုပေါင်း 177 → **81**; Reports ထဲမှာ 120 → **24**
  (voucher/slip ၁၈ + invoice/receipt ၃ + BaseReport +
  ReportParameterForms + ReportMenuInitializer + StarReorder)။
- ကျန်အဆင့်: VoucherTemplate (A4/A5/thermal slip ၁၈ + invoice/receipt ၃,
  LiveSale/NewSale ဆိုင်တာတွေ manual test နဲ့), StarReorder (Populate
  မရှိတဲ့ scaffold), empty placeholder ၁၀ ခု ဆုံးဖြတ်, BaseReport/
  ReportParameterForms ဖယ်။

## 7. တတိယအဆင့် ပြီးစီးမှု — Voucher/slip/invoice/receipt (2026-12-22)

- Engine တိုး: `Reports/Engine/VoucherReport.cs` (`VoucherTemplate` —
  A4/A5/Thermal80 paper, signature line option; `VoucherReportDocument` —
  thermal အတွက် content အလိုက် အမြင့်တွက်ပြီး page တစ်မျက်နှာတည်း၊
  TableReportDocument rendering ကို paper/font size နဲ့ ပြန်သုံး) +
  `Reports/Engine/ReportPdf.cs` (dependency-free PDF writer — page ကို
  GDI+ နဲ့ render ပြီး JPEG XObject အဖြစ် ထည့်တယ်၊ Pyidaungsu shaping
  print အတိုင်း ထိန်းတယ်၊ text selectable မဟုတ်တာ trade-off) +
  `Reports/VoucherReportBase.cs` (meta line / row / totals line,
  `ExportToPdf(Stream)` signature ထိန်းထားလို့ NewSale/LiveSale receipt
  caller တွေ မပြင်ရဘူး)။ TableTemplate မှာ CustomPageSetup/FontSizePt
  ထည့်တယ်။
- **Voucher/slip ၁၈ ခု** ပြောင်းပြီး: LiveSale slip (thermal) +
  LiveSale/StockAdjust/StockAssembly/StockReturn/StockTransfer A4/A5
  voucher များ (signature line ပါ) + Purchase/SalePrice/SubSale/
  Warehouse slip များ (မူလ A4 paper အတိုင်း ထိန်း — နာမည်သာ slip,
  column ၆–၇ ခု thermal မှာ မဆန့်လို့)။ Query/aggregation logic
  အတိအကျ ထိန်းထား၊ `GenerateSummaryAsync` က CSV မဟုတ်ဘဲ တကယ့်
  PDF byte ပြန်ပေးတယ်။
- **Invoice/receipt ၃ ခု**: SaleInvoice/PurchaseInvoice A4 + signature,
  SaleReceipt 80 mm thermal (translated header/label, ThankYou/
  VisitAgain footer)။ မူလ bug တွေ မှတ်တမ်းတင်ပြီး ထိန်းထား:
  invoice/receipt row ပထမ cell က `#` အစား qty၊ PurchaseInvoice
  header 7 column / row 4 cell မကိုက်တာကို row အတိုင်း 4 column
  ပြင်၊ `_purchaseDetails` ဘယ်တော့မှ မဖြည့်တဲ့ bug ကို ဒီအတိုင်း ထိန်း။
- **StarReorder**: scaffold မဟုတ်ဘူး — reorder query အစစ်ရှိပြီး menu
  entry ရှိလို့ မဖျက်ဘဲ VoucherTemplate ပြောင်းတယ်။ **Empty
  placeholder ၁၀ ခု ဖျက်ပြီး** (MonthlyPurchaseTransaction,
  PurchaseBySupplier, StockAssemblyVoucherSlip, StockBalance,
  StockLedger, StockTransfer, StockTransferVoucherSlip,
  SubSaleDetailSlip, SubSaleDetailSlipSingleLine, SupplierAging —
  class မရှိ၊ caller မရှိ၊ git history မှာ ပြန်ယူလို့ရတယ်)။
- **BaseReport ဖျက်ပြီး**၊ ReportParameterForms native WinForms
  (parameter key contract မပြောင်း; Entity code numeric ဖြစ်ရင်
  EntityId ပါ ထည့်ပေးလို့ viewer bug တစ်ခု ပျောက်တယ်)။
  WinForms ReportService က XtraReport dynamic/.repx loading အစား
  template document PDF ထုတ်တယ်; ReportsViewerForm မှာ
  VoucherReportBase native preview ချိတ်တယ်။
- Test: `VoucherReportEngineTests` (paper size, thermal height,
  signature CSV, PDF header/EOF)။
- DevExpress file စုစုပေါင်း 81 → **63**; Reports folder ထဲမှာ
  DevExpress code **0** (comment ပဲ ကျန်)။ XtraGrid 6, XtraEditors 54
  ကျန်တယ် (NewSale/LiveSale + shell/viewer စသည်)။
- ကျန်အဆင့်: NewSale/LiveSale grid+editors (manual test နဲ့),
  ReportsViewerForm/shell editors, DevExpress package ဖယ်ပြီး DX1001
  ပျောက်မယ်။ Windows ပေါ်မှာ thermal slip/invoice တကယ် print
  ထုတ်ပြီး Myanmar shaping + paper height စစ်ရန် လိုသေးတယ်။
