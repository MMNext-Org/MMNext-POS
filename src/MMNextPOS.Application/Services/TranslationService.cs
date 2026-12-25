using System.Collections.Generic;

namespace MMNextPOS.Application.Services
{
    public class TranslationService : ITranslationService
    {
        public LanguageType CurrentLanguage { get; private set; } = LanguageType.English;
        public event Action? LanguageChanged;

        private readonly Dictionary<string, Dictionary<LanguageType, string>> _translations;

        public TranslationService()
        {
            _translations = new Dictionary<string, Dictionary<LanguageType, string>>();
            InitializeTranslations();
        }

        public void SetLanguage(LanguageType language)
        {
            if (CurrentLanguage != language)
            {
                CurrentLanguage = language;
                LanguageChanged?.Invoke();
            }
        }

        public string GetText(string key)
        {
            if (_translations.TryGetValue(key, out var langMap))
            {
                if (langMap.TryGetValue(CurrentLanguage, out var text))
                {
                    return text;
                }
            }
            return key; // Return key as fallback
        }

        public bool TryGetText(string key, out string text)
        {
            text = key;
            if (_translations.TryGetValue(key, out var langMap) &&
                langMap.TryGetValue(CurrentLanguage, out var translated))
            {
                text = translated;
                return true;
            }
            return false;
        }

        private void InitializeTranslations()
        {
            AddTranslation("ReceiptNo", "Receipt No", "ပြေစာနံပါတ်");
            AddTranslation("Date", "Date", "နေ့စွဲ");
            AddTranslation("Customer", "Customer", "ဖောက်သည်");
            AddTranslation("Advance", "Advance Payment", "ကြိုတင်ပေးငွေ");
            AddTranslation("Item", "Item", "ပစ္စည်း");
            AddTranslation("Qty", "Qty", "အရေအတွက်");
            AddTranslation("Price", "Price", "ယူနစ်ဈေး");
            AddTranslation("Total", "Total", "စုစုပေါင်း");
            AddTranslation("Discount", "Discount", "လျှော့စျေး");
            AddTranslation("Tax", "Tax", "အခွန်");
            AddTranslation("Paid", "Paid", "ပေးချေငွေ");
            AddTranslation("Change", "Change", "ပြန်အမ်းငွေ");
            AddTranslation("ThankYou", "Thank you!", "ကျေးဇူးတင်ပါသည်!");
            AddTranslation("VisitAgain", "Please visit us again", "နောက်ထပ် လာရောက်ဝယ်ယူပါရန်");

            // Common UI strings
            AddTranslation("Save", "Save", "သိမ်းမည်");
            AddTranslation("Cancel", "Cancel", "ပယ်ဖျက်မည်");
            AddTranslation("ProductName", "Product Name", "ပစ္စည်းအမည်");
            AddTranslation("PriceLabel", "Price", "ဈေးနှုန်း");
            AddTranslation("QuantityLabel", "Quantity", "အရေအတွက်");
            AddTranslation("Confirm", "Confirm", "အတည်ပြုသည်");

            // Buttons & actions
            AddTranslation("OK", "OK", "ရပါသည်");
            AddTranslation("Delete", "Delete", "ဖျက်မည်");
            AddTranslation("Edit", "Edit", "ပြင်ဆင်မည်");
            AddTranslation("New", "New", "အသစ်ဖန်တီးမည်");
            AddTranslation("Add", "Add", "ထည့်သွင်းမည်");
            AddTranslation("Refresh", "Refresh", "ပြန်လည်စစ်ဆေးမည်");
            AddTranslation("Search", "Search", "ရှာဖွေပါ");
            AddTranslation("Export CSV", "Export CSV", "CSV ထုတ်ယူမည်");
            AddTranslation("Print", "Print", "ပရင့်ထုတ်မည်");
            AddTranslation("Print Receipt", "Print Receipt", "ပြေစာပရင့်ထုတ်မည်");
            AddTranslation("Close", "Close", "ပိတ်မည်");
            AddTranslation("Clear", "Clear", "ဖျက်ရှင်းမည်");
            AddTranslation("Clear Filters", "Clear Filters", "စစ်ထုတ်မှုများ ရှင်းလင်းမည်");
            AddTranslation("Browse", "Browse", "ရွေးချယ်မည်");
            AddTranslation("Select", "Select", "ရွေးချယ်ပါ");
            AddTranslation("Generate", "Generate", "ထုတ်လုပ်မည်");
            AddTranslation("Import", "Import", "တင်သွင်းမည်");
            AddTranslation("Apply", "Apply", "အသုံးပြုမည်");
            AddTranslation("Sign In", "Sign In", "ဝင်ရောက်မည်");
            AddTranslation("Logout", "Logout", "ထွက်မည်");
            AddTranslation("Exit", "Exit", "ပိတ်ထွက်မည်");
            AddTranslation("Change Password", "Change Password", "စကားဝှက်ပြောင်းမည်");
            AddTranslation("Reset Password", "Reset Password", "စကားဝှက်အသစ်သတ်မှတ်မည်");
            AddTranslation("Hold Sale", "Hold Sale", "အရောင်းဆိုင်းထားမည်");
            AddTranslation("Resume Sale", "Resume Sale", "ဆက်ရောင်းမည်");
            AddTranslation("Void Sale", "Void Sale", "အရောင်းဖျက်သိမ်းမည်");
            AddTranslation("New Sale", "New Sale", "အရောင်းအသစ်");
            AddTranslation("Live Sale", "Live Sale", "လက်ရှိအရောင်း");
            AddTranslation("Remove", "Remove", "ဖယ်ရှားမည်");
            AddTranslation("Copy", "Copy", "ကူးယူမည်");
            AddTranslation("History", "History", "မှတ်တမ်း");
            AddTranslation("Activate", "Activate", "ဖွင့်မည်");
            AddTranslation("Restore", "Restore", "ပြန်လည်ရယူမည်");
            AddTranslation("Import CSV", "Import CSV", "CSV တင်သွင်းမည်");
            AddTranslation("Import Customers", "Import Customers", "ဖောက်သည်များ တင်သွင်းမည်");
            AddTranslation("Import Suppliers", "Import Suppliers", "ပေးသွင်းသူများ တင်သွင်းမည်");
            AddTranslation("Database Connection Test", "Database Connection Test", "ဒေတာဘေ့စ်ချိတ်ဆက်မှု စမ်းသပ်ခြင်း");
            AddTranslation("Test Connection", "Test Connection", "ချိတ်ဆက်မှု စမ်းသပ်မည်");
            AddTranslation("Get Server Info", "Get Server Info", "ဆာဗာအချက်အလက်ရယူမည်");
            AddTranslation("AR Ageing", "AR Ageing", "ရရန်ကျန်ငွေ Ageing");

            // Sales list (commercial POS sales page)
            AddTranslation("Today", "Today", "ဒီနေ့");
            AddTranslation("This Week", "This Week", "ဒီအပတ်");
            AddTranslation("This Month", "This Month", "ဒီလ");
            AddTranslation("Custom", "Custom", "ရက်ရွေးမည်");
            AddTranslation("Cashier", "Cashier", "ငွေကိုင်");
            AddTranslation("Payment Method", "Payment Method", "ပေးချေမှုနည်း");
            AddTranslation("Invoice No", "Invoice No", "ပြေစာနံပါတ်");
            AddTranslation("Items", "Items", "ပစ္စည်းအရေအတွက်");
            AddTranslation("Subtotal", "Subtotal", "ပေါင်းလဒ်");
            AddTranslation("Total Sales", "Total Sales", "စုစုပေါင်းအရောင်း");
            AddTranslation("Invoices", "Invoices", "ပြေစာအရေအတွက်");
            AddTranslation("Average Bill", "Average Bill", "ပျမ်းမျှ ပြေစာ");
            AddTranslation("Total Discount", "Total Discount", "စုစုပေါင်း လျှော့စျေး");
            AddTranslation("Return", "Return", "ပြန်အမ်းမည်");
            AddTranslation("Resume Draft", "Resume Draft", "မူကြမ်းဆက်လုပ်မည်");
            AddTranslation("View Details", "View Details", "အသေးစိတ်ကြည့်မည်");
            AddTranslation("Sale Details", "Sale Details", "အရောင်းအသေးစိတ်");
            AddTranslation("Walk-in", "Walk-in", "လမ်းလျှောက်ဖောက်သည်");
            AddTranslation("Completed", "Completed", "ပြီးစီးသည်");
            AddTranslation("Voided", "Voided", "ဖျက်သိမ်းပြီး");
            AddTranslation("Returned", "Returned", "ပြန်အမ်းပြီး");
            AddTranslation("PartiallyReturned", "Partially Returned", "တစ်စိတ်တစ်ပိုင်း ပြန်အမ်းပြီး");
            AddTranslation("Refund Method", "Refund Method", "ပြန်အမ်းနည်းလမ်း");
            AddTranslation("Process Return", "Process Return", "ပြန်အမ်းဆောင်ရွက်မည်");
            AddTranslation("Return Qty", "Return Qty", "ပြန်အမ်းအရေအတွက်");

            // Field labels
            AddTranslation("Name", "Name", "အမည်");
            AddTranslation("Code", "Code", "ကုဒ်");
            AddTranslation("Description", "Description", "ဖော်ပြချက်");
            AddTranslation("Status", "Status", "အခြေအနေ");
            AddTranslation("Phone", "Phone", "ဖုန်းနံပါတ်");
            AddTranslation("Email", "Email", "အီးမေးလ်");
            AddTranslation("Address", "Address", "လိပ်စာ");
            AddTranslation("Username", "Username", "အသုံးပြုသူအမည်");
            AddTranslation("Password", "Password", "စကားဝှက်");
            AddTranslation("Current Password", "Current Password", "လက်ရှိစကားဝှက်");
            AddTranslation("New Password", "New Password", "စကားဝှက်အသစ်");
            AddTranslation("Confirm New Password", "Confirm New Password", "စကားဝှက်အသစ်အတည်ပြုပါ");
            AddTranslation("Show password", "Show password", "စကားဝှက်ပြမည်");
            AddTranslation("Remember me", "Remember me", "မှတ်ထားမည်");
            AddTranslation("Location", "Location", "တည်နေရာ");
            AddTranslation("Company", "Company", "ကုမ္ပဏီ");
            AddTranslation("Company Name", "Company Name", "ကုမ္ပဏီအမည်");
            AddTranslation("Customer Name", "Customer Name", "ဖောက်သည်အမည်");
            AddTranslation("Customer Phone", "Customer Phone", "ဖောက်သည်ဖုန်းနံပါတ်");
            AddTranslation("Product", "Product", "ပစ္စည်း");
            AddTranslation("Supplier", "Supplier", "ပေးသွင်းသူ");
            AddTranslation("Category", "Category", "အမျိုးအစား");
            AddTranslation("All", "All", "အားလုံး");
            AddTranslation("Uncategorized", "Uncategorized", "အမျိုးအစားမရှိ");
            AddTranslation("No products match. Pick another category or clear the search.", "No products match. Pick another category or clear the search.", "ကိုက်ညီတဲ့ ပစ္စည်း မရှိပါ။ အမျိုးအစား ပြောင်းပါ သို့မဟုတ် ရှာဖွေမှု ရှင်းပါ။");
            AddTranslation("Showing {0} of {1} — search or pick a category to narrow down.", "Showing {0} of {1} — search or pick a category to narrow down.", "{1} ခုထဲက {0} ခု ပြထားတယ် — ရှာပါ သို့မဟုတ် အမျိုးအစား ရွေးပါ။");
            AddTranslation("{0} products — tap a tile to add it to the sale.", "{0} products — tap a tile to add it to the sale.", "ပစ္စည်း {0} ခု — tile ကို နှိပ်ရင် အရောင်းထဲ ဝင်မယ်။");
            AddTranslation("Unit", "Unit", "ယူနစ်");
            AddTranslation("From", "From", "မှ");
            AddTranslation("To", "To", "သို့");
            AddTranslation("Date From", "Date From", "စတင်ရက်စွဲ");
            AddTranslation("Date To", "Date To", "ပြီးဆုံးရက်စွဲ");
            AddTranslation("Notes", "Notes", "မှတ်ချက်");
            AddTranslation("Amount", "Amount", "ပမာဏ");
            AddTranslation("Total Amount", "Total Amount", "စုစုပေါင်းပမာဏ");
            AddTranslation("Quantity", "Quantity", "အရေအတွက်");
            AddTranslation("Reason", "Reason", "အကြောင်းပြချက်");
            AddTranslation("Type", "Type", "အမျိုးအစား");
            AddTranslation("Payment", "Payment", "ငွေပေးချေမှု");
            AddTranslation("Payment Type", "Payment Type", "ငွေပေးချေမှုအမျိုးအစား");
            AddTranslation("Paid By", "Paid By", "ပေးချေသူ");
            AddTranslation("Paid Amount", "Paid Amount", "ပေးချေပြီးပမာဏ");
            AddTranslation("Rate", "Rate", "နှုန်းထား");
            AddTranslation("Exchange Rate", "Exchange Rate", "ငွေလဲလှယ်နှုန်း");
            AddTranslation("Culture Code", "Culture Code", "ယဉ်ကျေးမှုကုဒ်");
            AddTranslation("Native Name", "Native Name", "သက်ဆိုင်ရာဘာသာအမည်");
            AddTranslation("Default", "Default", "မူရင်းတန်ဖိုး");
            AddTranslation("Is Active", "Is Active", "အသုံးပြုပါ");
            AddTranslation("Method", "Method", "နည်းလမ်း");
            AddTranslation("Month", "Month", "လ");
            AddTranslation("Year", "Year", "နှစ်");
            AddTranslation("Ready", "Ready", "အသင့်ဖြစ်ပါသည်");
            AddTranslation("Loading", "Loading", "ဖွင့်နေပါသည်");
            AddTranslation("Processing...", "Processing...", "လုပ်ဆောင်နေပါသည်...");

            // Grid column headers
            AddTranslation("Action", "Action", "လုပ်ဆောင်ချက်");
            AddTranslation("ID", "ID", "အိုင်ဒီ");
            AddTranslation("Sale", "Sale", "အရောင်း");
            AddTranslation("Sales", "Sales", "အရောင်းများ");
            AddTranslation("Sale #", "Sale #", "အရောင်းနံပါတ်");
            AddTranslation("Draft #", "Draft #", "ကြိုစာတမ်း နံပါတ်");
            AddTranslation("Purchase", "Purchase", "ဝယ်ယူမှု");
            AddTranslation("Invoice #", "Invoice #", "ငွေတောင်းခံလွှာ နံပါတ်");
            AddTranslation("Payment #", "Payment #", "ငွေပေးချေမှု နံပါတ်");
            AddTranslation("Return #", "Return #", "ပြန်ပေးမှု နံပါတ်");
            AddTranslation("Movement #", "Movement #", "စတော့ရွေ့ပြောင်း နံပါတ်");
            AddTranslation("Transfer #", "Transfer #", "လွှဲပြောင်း နံပါတ်");
            AddTranslation("Serial #", "Serial #", "စီးရီးနယ်နံပါတ်");
            AddTranslation("Product #", "Product #", "ပစ္စည်း နံပါတ်");
            AddTranslation("Expense #", "Expense #", "ကုန်ကျစရိတ် နံပါတ်");
            AddTranslation("Stock", "Stock", "စတော့");
            AddTranslation("Balance", "Balance", "လက်ကျန်");
            AddTranslation("Debit", "Debit", "ထုတ်ငွေ");
            AddTranslation("Credit", "Credit", "ဝင်ငွေ");
            AddTranslation("Count", "Count", "အရေအတွက်");
            AddTranslation("Details", "Details", "အသေးစိတ်");
            AddTranslation("Received Date", "Received Date", "လက်ခံရက်စွဲ");
            AddTranslation("Line Total", "Line Total", "ကြောင်းစုပေါင်း");
            AddTranslation("Total Cost", "Total Cost", "စုစုပေါင်းကုန်ကျစရိတ်");
            AddTranslation("Unit Price", "Unit Price", "ယူနစ်ဈေး");
            AddTranslation("Unit Cost", "Unit Cost", "ယူနစ်ကုန်ကျစရိတ်");
            AddTranslation("Timestamp", "Timestamp", "အချိန်ကိုက်");
            AddTranslation("Performed By", "Performed By", "လုပ်ဆောင်သူ");
            AddTranslation("Recommendation", "Recommendation", "အကြံပြုချက်");
            AddTranslation("From Location", "From Location", "မှ တည်နေရာ");
            AddTranslation("To Location", "To Location", "သို့ တည်နေရာ");
            AddTranslation("Transfer Date", "Transfer Date", "လွှဲပြောင်းရက်စွဲ");
            AddTranslation("Assembly", "Assembly", "ပေါင်းစပ်မှု");
            AddTranslation("Failed", "Failed", "မအောင်မြင်");
            AddTranslation("Processed", "Processed", "လုပ်ဆောင်ပြီး");
            AddTranslation("Source", "Source", "ရင်းမြစ်");
            AddTranslation("Target", "Target", "ပန်းတိုင်");
            AddTranslation("Frequency", "Frequency", "ကြိမ်နှုန်း");
            AddTranslation("Port", "Port", "ပို့က်");
            AddTranslation("SMTP Host", "SMTP Host", "SMTP ဟုစ်");
            AddTranslation("IP Address", "IP Address", "IP လိပ်စာ");
            AddTranslation("Last Login", "Last Login", "နောက်ဆုံးဝင်ရောက်ချိန်");
            AddTranslation("Last Run", "Last Run", "နောက်ဆုံး လုပ်ဆောင်ချိန်");
            AddTranslation("Last Status", "Last Status", "နောက်ဆုံး အခြေအနေ");
            AddTranslation("Schedule", "Schedule", "အစီအစဉ်");
            AddTranslation("Icon", "Icon", "အိုင်ကွန်");
            AddTranslation("Font Family", "Font Family", "ဖောင့်အမျိုးအစား");
            AddTranslation("Font Size", "Font Size", "ဖောင့်အရွယ်အစား");
            AddTranslation("Primary Color", "Primary Color", "အဓိကအရောင်");
            AddTranslation("Secondary Color", "Secondary Color", "ဒုတိယအရောင်");
            AddTranslation("Background", "Background", "နောက်ခံ");
            AddTranslation("Text Color", "Text Color", "စာသားအရောင်");
            AddTranslation("Module", "Module", "မော်ဂျူး");
            AddTranslation("Full Name", "Full Name", "အမည်အပြည့်");
            AddTranslation("Contact Person", "Contact Person", "ဆက်သွယ်ရန်ပုဂ္ဂိုလ်");
            AddTranslation("Credit Limit", "Credit Limit", "အကြွေးကန့်သတ်ချက်");
            AddTranslation("Display Order", "Display Order", "ပြသမှုအစဉ်");
            AddTranslation("Active", "Active", "အသုံးပြုပါ");
            AddTranslation("Vendor", "Vendor", "ပေးသွင်းသူ");
            AddTranslation("Net", "Net", "အသား");
            AddTranslation("Backup Path", "Backup Path", "အရန်သိမ်းရာနေရာ");
            AddTranslation("Symbol", "Symbol", "သင်္ကေတ");


            // Sidebar menu groups & pages
            AddTranslation("Dashboard", "Dashboard", "ဒက်ရှ်ဘုတ်");
            AddTranslation("Products", "Products", "ပစ္စည်းများ");
            AddTranslation("Customers", "Customers", "ဖောက်သည်များ");
            AddTranslation("Cash Shift", "Cash Shift", "ငွေသိမ်းအလှည့်");
            AddTranslation("Cash Sales", "Cash Sales", "ငွေသားအရောင်း");
            AddTranslation("Card / QR Sales", "Card / QR Sales", "ကတ်/QR အရောင်း");
            AddTranslation("Refunds", "Refunds", "ပြန်အမ်းငွေ");
            AddTranslation("Cash In", "Cash In", "ငွေဝင်");
            AddTranslation("Cash Out", "Cash Out", "ငွေထွက်");
            AddTranslation("Expected Cash", "Expected Cash", "မျှော်မှန်းငွေသား");
            AddTranslation("Opening Float", "Opening Float", "အဖွင့်ငွေရင်း");
            AddTranslation("Float", "Float", "ငွေရင်း");
            AddTranslation("Open Shift — Opening Float (Ks)", "Open Shift — Opening Float (Ks)", "အလှည့်ဖွင့်ရန် — အဖွင့်ငွေရင်း (ကျပ်)");
            AddTranslation("Cash In / Out (reason required)", "Cash In / Out (reason required)", "ငွေဝင်/ငွေထွက် (အကြောင်းပြချက် လိုအပ်သည်)");
            AddTranslation("Shift Report", "Shift Report", "အလှည့်အစီရင်ခံစာ");
            AddTranslation("Close note", "Close note", "ပိတ်သိမ်းမှတ်ချက်");
            AddTranslation("Denomination Count — ငွေရေတွက်ရန်", "Denomination Count — ငွေရေတွက်ရန်", "ငွေရေတွက်ရန်");
            AddTranslation("Note (Ks)", "Note (Ks)", "ငွေစက္ကူ (ကျပ်)");
            AddTranslation("Counted total", "Counted total", "ရေတွက်ပြီးစုစုပေါင်း");
            AddTranslation("Variance", "Variance", "ကွာဟချက်");
            AddTranslation("Over", "Over", "ပိုနေသည်");
            AddTranslation("Short", "Short", "လိုနေသည်");
            AddTranslation("Balanced", "Balanced", "ကိုက်ညီသည်");
            AddTranslation("Shift History", "Shift History", "အလှည့်မှတ်တမ်း");
            AddTranslation("Shift #", "Shift #", "အလှည့်နံပါတ်");
            AddTranslation("Opened", "Opened", "ဖွင့်ချိန်");
            AddTranslation("Closed", "Closed", "ပိတ်ချိန်");
            AddTranslation("Counted Cash", "Counted Cash", "ရေတွက်ပြီးငွေသား");
            AddTranslation("Terminal", "Terminal", "စက်အမည်");
            AddTranslation("Duration", "Duration", "ကြာချိန်");
            AddTranslation("X Report (Read)", "X Report (Read)", "X Report (ကြည့်ရန်)");
            AddTranslation("Z Report — Close Shift", "Z Report — Close Shift", "Z Report — အလှည့်ပိတ်မည်");
            AddTranslation("Print Report", "Print Report", "အစီရင်ခံစာ ပုံနှိပ်မည်");
            AddTranslation("Time", "Time", "အချိန်");
            AddTranslation("No open shift. Enter the opening float and open a shift before selling.", "No open shift. Enter the opening float and open a shift before selling.", "ဖွင့်ထားသော အလှည့် မရှိပါ။ မရောင်းခင် အဖွင့်ငွေရင်း ထည့်ပြီး အလှည့်ဖွင့်ပါ။");
            AddTranslation("Variance is not zero. Enter a close note explaining the difference before closing the shift.", "Variance is not zero. Enter a close note explaining the difference before closing the shift.", "ကွာဟချက် ရှိနေသည်။ အလှည့်မပိတ်ခင် ကွာဟချက် အကြောင်းပြချက်ကို ပိတ်သိမ်းမှတ်ချက်တွင် ရေးပါ။");
            AddTranslation("Required when variance is not zero", "Required when variance is not zero", "ကွာဟချက်ရှိလျှင် မဖြစ်မနေ ရေးရမည်");
            AddTranslation("Sale Drafts", "Sale Drafts", "အရောင်းမူကြမ်းများ");
            AddTranslation("Sales Returns", "Sales Returns", "အရောင်းပြန်ပေးမှုများ");
            AddTranslation("Outstanding", "Outstanding", "ရရန်ကျန်များ");
            AddTranslation("Sale Price History", "Sale Price History", "ရောင်းဈေးမှတ်တမ်း");
            AddTranslation("Inventory", "Inventory", "စတော့");
            AddTranslation("Categories", "Categories", "အမျိုးအစားများ");
            AddTranslation("Units", "Units", "ယူနစ်များ");
            AddTranslation("Groups", "Groups", "အုပ်စုများ");
            AddTranslation("Assemblies (BOM)", "Assemblies (BOM)", "ပေါင်းစပ်မှုများ");
            AddTranslation("Serial Numbers", "Serial Numbers", "စီးရီးနံပါတ်များ");
            AddTranslation("Stock Movements", "Stock Movements", "စတော့ရွေ့ပြောင်းမှုများ");
            AddTranslation("Stock Transfers", "Stock Transfers", "စတော့လွှဲပြောင်းမှုများ");
            AddTranslation("Stocktake", "Stocktake", "စတော့ရေတွက်ခြင်း");
            AddTranslation("Received Transfers", "Received Transfers", "လက်ခံလွှဲပြောင်းမှုများ");
            AddTranslation("Sale Price Transfers", "Sale Price Transfers", "ရောင်းဈေးလွှဲပြောင်းမှုများ");
            AddTranslation("Locations", "Locations", "တည်နေရာများ");
            AddTranslation("Remote Warehouses", "Remote Warehouses", "အဝေးဂိုဒေါင်များ");
            AddTranslation("Purchases", "Purchases", "ဝယ်ယူမှုများ");
            AddTranslation("Purchase Returns", "Purchase Returns", "ဝယ်ယူမှုပြန်ပေးမှုများ");
            AddTranslation("Suppliers", "Suppliers", "ပေးသွင်းသူများ");
            AddTranslation("Finance", "Finance", "ဘဏ္ဍာရေး");
            AddTranslation("Financial View", "Financial View", "ဘဏ္ဍာရေးအမြင်");
            AddTranslation("Expenses", "Expenses", "ကုန်ကျစရိတ်များ");
            AddTranslation("Expense Types", "Expense Types", "ကုန်ကျစရိတ်အမျိုးအစားများ");
            AddTranslation("Journal Vouchers", "Journal Vouchers", "ဂျာနယ်ဘောင်ချာများ");
            AddTranslation("Payments", "Payments", "ငွေပေးချေမှုများ");
            AddTranslation("Payment Report", "Payment Report", "ငွေပေးချေမှုအစီရင်ခံစာ");
            AddTranslation("Taxes", "Taxes", "အခွန်များ");
            AddTranslation("Discounts", "Discounts", "လျှော့စျေးများ");
            AddTranslation("Currencies", "Currencies", "ငွေကြေးများ");
            AddTranslation("Reports", "Reports", "အစီရင်ခံစာများ");
            AddTranslation("Data View", "Data View", "ဒေတာအမြင်");
            AddTranslation("Dashboard Widgets", "Dashboard Widgets", "ဒက်ရှ်ဘုတ်ဝစ်ဂျက်များ");
            AddTranslation("Report Menus", "Report Menus", "အစီရင်ခံစာမီနူးများ");
            AddTranslation("Settings", "Settings", "ဆက်တင်များ");
            AddTranslation("Account", "Account", "အကောင့်");
            AddTranslation("Companies", "Companies", "ကုမ္ပဏီများ");
            AddTranslation("AI Assistant", "AI Assistant", "AI လက်ထောက်");
            AddTranslation("Users", "Users", "အသုံးပြုသူများ");
            AddTranslation("Roles", "Roles", "အခန်းကဏ္ဍများ");
            AddTranslation("Menu Permissions", "Menu Permissions", "မီနူးခွင့်ပြုချက်များ");
            AddTranslation("Themes", "Themes", "အပြင်အဆင်များ");
            AddTranslation("Languages", "Languages", "ဘာသာစကားများ");
            AddTranslation("Printers", "Printers", "ပရင်တာများ");
            AddTranslation("Devices", "Devices", "စက်ပစ္စည်းများ");
            AddTranslation("Email Settings", "Email Settings", "အီးမေးလ်ဆက်တင်");
            AddTranslation("Backups", "Backups", "အရန်သိမ်းမှုများ");
            AddTranslation("Data Migrations", "Data Migrations", "ဒေတာပြောင်းရွှေ့မှု");
            AddTranslation("DB Connection Test", "DB Connection Test", "ဒေတာဘေ့စ်ချိတ်ဆက်မှု စမ်းသပ်ခြင်း");
            AddTranslation("Super Admin", "Super Admin", "စူပါအက်ဒမင်");
            AddTranslation("Appearance", "Appearance", "အသွင်အပြင်");


            // UI audit additions: buttons, labels, prompts and messages
            AddTranslation("Error", "Error", "အမှား");
            AddTranslation("Info", "Info", "အချက်အလက်");
            AddTranslation("Information", "Information", "အချက်အလက်");
            AddTranslation("Validation Error", "Validation Error", "စစ်ဆေးမှုအမှား");
            AddTranslation("DeleteConfirm", "DeleteConfirm", "{0} '{1}' ကို ဖျက်မှာ သေချာလား?");
            AddTranslation("Failed to load data", "Failed to load data", "ဒေတာ ဖွင့်လို့ မရပါ");
            AddTranslation("Export failed", "Export failed", "CSV ထုတ်လို့ မရပါ");
            AddTranslation("Exported to", "Exported to", "ထုတ်ပြီးပါပြီ");
            AddTranslation("Recent backups", "Recent backups", "မကြာသေးမီ အရန်သိမ်းမှုများ");
            AddTranslation("Recent migration steps", "Recent migration steps", "မကြာသေးမီ ဒေတာပြောင်းရွှေ့မှု အဆင့်များ");
            AddTranslation("PAY / Save Sale", "PAY / Save Sale", "ငွေပေးချေပြီး အရောင်းသိမ်းမည်");
            AddTranslation("Hold Draft", "Hold Draft", "မူကြမ်းဆိုင်းထားမည်");
            AddTranslation("Cancel / Void", "Cancel / Void", "ပယ်ဖျက် / ဖျက်သိမ်းမည်");
            AddTranslation("Filters", "Filters", "စစ်ထုတ်မှုများ");
            AddTranslation("Export", "Export", "ထုတ်ယူမည်");
            AddTranslation("Export PDF", "Export PDF", "PDF ထုတ်ယူမည်");
            AddTranslation("Export to CSV", "Export to CSV", "CSV ထုတ်ယူမည်");
            AddTranslation("Register Business", "Register Business", "လုပ်ငန်းမှတ်ပုံတင်မည်");
            AddTranslation("Online / Local DB", "Online / Local DB", "Online / Local DB");
            AddTranslation("Expense", "Expense", "ကုန်ကျစရိတ်");
            AddTranslation("Income", "Income", "ဝင်ငွေ");
            AddTranslation("+ Add Tender", "+ Add Tender", "ငွေပေးချေမှု ထပ်ထည့်မည်");
            AddTranslation("Add Tender", "Add Tender", "ငွေပေးချေမှု ထပ်ထည့်မည်");
            AddTranslation("Add Line", "Add Line", "ကြောင်းထည့်မည်");
            AddTranslation("Add Product", "Add Product", "ပစ္စည်းထည့်မည်");
            AddTranslation("Adjust", "Adjust", "ညှိမည်");
            AddTranslation("Approve", "Approve", "အတည်ပြုမည်");
            AddTranslation("Cancel Run", "Cancel Run", "လုပ်ဆောင်မှု ပယ်ဖျက်မည်");
            AddTranslation("Cancel Stocktake", "Cancel Stocktake", "စတော့ရေတွက်မှု ပယ်ဖျက်မည်");
            AddTranslation("Cash", "Cash", "ငွေသား");
            AddTranslation("Cashier PIN Login", "Cashier PIN Login", "Cashier PIN ဖြင့် ဝင်ရန်");
            AddTranslation("Complete & Adjust Stock", "Complete & Adjust Stock", "ပြီးစီးပြီး စတော့ညှိမည်");
            AddTranslation("Create", "Create", "ဖန်တီးမည်");
            AddTranslation("Create Admin Account", "Create Admin Account", "Admin အကောင့် ဖန်တီးမည်");
            AddTranslation("Exact", "Exact", "အတိအကျ");
            AddTranslation("Load Report", "Load Report", "အစီရင်ခံစာ ဖွင့်မည်");
            AddTranslation("New Customer Outstanding", "New Customer Outstanding", "ဖောက်သည် ရရန်ကျန် အသစ်");
            AddTranslation("New Journal Voucher", "New Journal Voucher", "ဂျာနယ်ဘောင်ချာ အသစ်");
            AddTranslation("New Price", "New Price", "ဈေးအသစ်");
            AddTranslation("New Supplier Outstanding", "New Supplier Outstanding", "ပေးသွင်းသူ ရရန်ကျန် အသစ်");
            AddTranslation("Old Price", "Old Price", "ဈေးအဟောင်း");
            AddTranslation("Open Cash Drawer", "Open Cash Drawer", "ငွေအံဆွဲ ဖွင့်မည်");
            AddTranslation("Open Shift", "Open Shift", "အလှည့်ဖွင့်မည်");
            AddTranslation("Provision Tenant", "Provision Tenant", "Tenant အသစ် ဖန်တီးမည်");
            AddTranslation("Print Test Page", "Print Test Page", "စမ်းသပ်စာမျက်နှာ ပရင့်ထုတ်မည်");
            AddTranslation("Re-issue Activation Code", "Re-issue Activation Code", "Activation Code ပြန်ထုတ်မည်");
            AddTranslation("Record Movement", "Record Movement", "ရွေ့ပြောင်းမှု မှတ်တမ်းတင်မည်");
            AddTranslation("Refresh List", "Refresh List", "စာရင်း ပြန်ဖွင့်မည်");
            AddTranslation("Register", "Register", "မှတ်ပုံတင်မည်");
            AddTranslation("Remove Line", "Remove Line", "ကြောင်းဖယ်မည်");
            AddTranslation("Remove Selected Component", "Remove Selected Component", "ရွေးထားသော အစိတ်အပိုင်း ဖယ်မည်");
            AddTranslation("Reset User Password", "Reset User Password", "အသုံးပြုသူ စကားဝှက် ပြန်သတ်မှတ်မည်");
            AddTranslation("Resume", "Resume", "ဆက်လုပ်မည်");
            AddTranslation("Run Audit", "Run Audit", "စစ်ဆေးမှု လုပ်မည်");
            AddTranslation("Run Backup", "Run Backup", "အရန်သိမ်းမည်");
            AddTranslation("Run Migration", "Run Migration", "ဒေတာပြောင်းရွှေ့မှု လုပ်မည်");
            AddTranslation("Save Counts", "Save Counts", "ရေတွက်ထားတာ သိမ်းမည်");
            AddTranslation("Save Scanner Settings", "Save Scanner Settings", "Scanner ဆက်တင် သိမ်းမည်");
            AddTranslation("Select Draft to Resume", "Select Draft to Resume", "ဆက်လုပ်မည့် မူကြမ်း ရွေးပါ");
            AddTranslation("Select Product", "Select Product", "ပစ္စည်း ရွေးပါ");
            AddTranslation("Select User", "Select User", "အသုံးပြုသူ ရွေးပါ");
            AddTranslation("Select from List", "Select from List", "စာရင်းထဲက ရွေးပါ");
            AddTranslation("Split Payment", "Split Payment", "ငွေခွဲပေးချေမှု");
            AddTranslation("Start New Stocktake", "Start New Stocktake", "စတော့ရေတွက်မှု အသစ် စမည်");
            AddTranslation("Use Split Payment", "Use Split Payment", "ငွေခွဲပေးချေမှု သုံးမည်");
            AddTranslation("Use counted total as Opening Float", "Use counted total as Opening Float", "ရေတွက်ထားသော စုစုပေါင်းကို Opening Float အဖြစ် သုံးမည်");
            AddTranslation("Clear Cache", "Clear Cache", "Cache ရှင်းမည်");
            AddTranslation("Rebuild Indexes", "Rebuild Indexes", "Index ပြန်ဆောက်မည်");
            AddTranslation("Vacuum Database", "Vacuum Database", "ဒေတာဘေ့စ် ရှင်းလင်းမည်");
            AddTranslation("View", "View", "ကြည့်မည်");
            AddTranslation("Barcode", "Barcode", "ဘားကုဒ်");
            AddTranslation("SKU", "SKU", "SKU");
            AddTranslation("Cost", "Cost", "ကုန်ကျစရိတ်");
            AddTranslation("City", "City", "မြို့");
            AddTranslation("Contact", "Contact", "ဆက်သွယ်ရန်");
            AddTranslation("Copies", "Copies", "မိတ္တူအရေအတွက်");
            AddTranslation("Document", "Document", "စာရွက်စာတမ်း");
            AddTranslation("Drawer", "Drawer", "ငွေအံဆွဲ");
            AddTranslation("Enabled", "Enabled", "ဖွင့်ထားသည်");
            AddTranslation("General", "General", "အထွေထွေ");
            AddTranslation("Order", "Order", "အစဉ်");
            AddTranslation("Paper", "Paper", "စာရွက်");
            AddTranslation("Printer", "Printer", "ပရင်တာ");
            AddTranslation("Reference", "Reference", "ကိုးကားချက်");
            AddTranslation("Size", "Size", "အရွယ်အစား");
            AddTranslation("Storage", "Storage", "သိုလှောင်မှု");
            AddTranslation("Visible", "Visible", "မြင်ရသည်");
            AddTranslation("Widget", "Widget", "ဝစ်ဂျက်");
            AddTranslation("Flag", "Flag", "အလံ");
            AddTranslation("Issue", "Issue", "ထုတ်ပေးမှု");
            AddTranslation("Received", "Received", "လက်ခံပြီး");
            AddTranslation("Financial", "Financial", "ဘဏ္ဍာရေး");
            AddTranslation("Original Purchase", "Original Purchase", "မူရင်းဝယ်ယူမှု");
            AddTranslation("Original Sale", "Original Sale", "မူရင်းအရောင်း");
            AddTranslation("Output Product", "Output Product", "ထွက်ပစ္စည်း");
            AddTranslation("Parent Group", "Parent Group", "မိခင်အုပ်စု");
            AddTranslation("Parent Code", "Parent Code", "မိခင်ကုဒ်");
            AddTranslation("Menu Code", "Menu Code", "မီနူးကုဒ်");
            AddTranslation("Form Name", "Form Name", "ဖောင်အမည်");
            AddTranslation("Report File", "Report File", "အစီရင်ခံစာဖိုင်");
            AddTranslation("Is Report", "Is Report", "အစီရင်ခံစာဖြစ်သည်");
            AddTranslation("From Address", "From Address", "ပို့သူလိပ်စာ");
            AddTranslation("From Name", "From Name", "ပို့သူအမည်");
            AddTranslation("API URL", "API URL", "API URL");
            AddTranslation("Accent Color", "Accent Color", "အသားပေးအရောင်");
            AddTranslation("Accepted Date", "Accepted Date", "လက်ခံရက်စွဲ");
            AddTranslation("Batch ID", "Batch ID", "အသုတ်နံပါတ်");
            AddTranslation("Changed By", "Changed By", "ပြောင်းလဲသူ");
            AddTranslation("Chars/Line", "Chars/Line", "တစ်ကြောင်းလျှင် စာလုံး");
            AddTranslation("Data Source", "Data Source", "ဒေတာရင်းမြစ်");
            AddTranslation("Effective Date", "Effective Date", "အကျိုးသက်ရောက်ရက်");
            AddTranslation("Last Sync", "Last Sync", "နောက်ဆုံး Sync");
            AddTranslation("Location ID", "Location ID", "တည်နေရာနံပါတ်");
            AddTranslation("Max Amount", "Max Amount", "အများဆုံးပမာဏ");
            AddTranslation("Min Amount", "Min Amount", "အနည်းဆုံးပမာဏ");
            AddTranslation("Min Stock", "Min Stock", "အနည်းဆုံးစတော့");
            AddTranslation("Payment Terms (Days)", "Payment Terms (Days)", "ငွေပေးချေမှု သက်တမ်း (ရက်)");
            AddTranslation("Product ID", "Product ID", "ပစ္စည်းနံပါတ်");
            AddTranslation("Reg. Number", "Reg. Number", "မှတ်ပုံတင်နံပါတ်");
            AddTranslation("Retention (d)", "Retention (d)", "သိမ်းဆည်းရက်");
            AddTranslation("Role ID", "Role ID", "အခန်းကဏ္ဍနံပါတ်");
            AddTranslation("Serial Number", "Serial Number", "စီးရီးနံပါတ်");
            AddTranslation("Tax ID", "Tax ID", "အခွန်နံပါတ်");
            AddTranslation("Time Range", "Time Range", "အချိန်အပိုင်းအခြား");
            AddTranslation("Transfer No", "Transfer No", "လွှဲပြောင်းနံပါတ်");
            AddTranslation("Verification Code", "Verification Code", "အတည်ပြုကုဒ်");
            AddTranslation("Voucher #", "Voucher #", "ဘောင်ချာနံပါတ်");
            AddTranslation("Warranty Expiry", "Warranty Expiry", "အာမခံသက်တမ်းကုန်ရက်");
            AddTranslation("Width (mm)", "Width (mm)", "အကျယ် (mm)");
            AddTranslation("Assembly #", "Assembly #", "ပေါင်းစပ်မှုနံပါတ်");
            AddTranslation("Auto Cut", "Auto Cut", "အလိုအလျောက် ဖြတ်မည်");
            AddTranslation("Beep on scan", "Beep on scan", "Scan လုပ်ရင် အသံမြည်မည်");
            AddTranslation("Blind count", "Blind count", "မျက်မမြင် ရေတွက်မှု");
            AddTranslation("By Code/Number", "By Code/Number", "ကုဒ်/နံပါတ်ဖြင့်");
            AddTranslation("Include detailed breakdown", "Include detailed breakdown", "အသေးစိတ် ခွဲခြမ်းပြမည်");
            AddTranslation("Low Stock Items", "Low Stock Items", "စတော့နည်းသော ပစ္စည်းများ");
            AddTranslation("Recent Sales", "Recent Sales", "မကြာသေးမီ အရောင်းများ");
            AddTranslation("Sales by Day", "Sales by Day", "နေ့အလိုက် အရောင်း");
            AddTranslation("Top Selling Products", "Top Selling Products", "အရောင်းရဆုံး ပစ္စည်းများ");
            AddTranslation("Monthly Expense Summary", "Monthly Expense Summary", "လစဉ် ကုန်ကျစရိတ် အကျဉ်းချုပ်");
            AddTranslation("Monthly Income vs Expense", "Monthly Income vs Expense", "လစဉ် ဝင်ငွေ နှင့် ကုန်ကျစရိတ်");
            AddTranslation("Expense Monthly Summary", "Expense Monthly Summary", "ကုန်ကျစရိတ် လစဉ် အကျဉ်းချုပ်");
            AddTranslation("Data View Dashboard", "Data View Dashboard", "ဒေတာအမြင် ဒက်ရှ်ဘုတ်");
            AddTranslation("Financial View Dashboard", "Financial View Dashboard", "ဘဏ္ဍာရေးအမြင် ဒက်ရှ်ဘုတ်");
            AddTranslation("Quick Summary Dashboard", "Quick Summary Dashboard", "အမြန် အကျဉ်းချုပ် ဒက်ရှ်ဘုတ်");
            AddTranslation("Outstanding Management", "Outstanding Management", "ရရန်ကျန် စီမံခန့်ခွဲမှု");
            AddTranslation("Reports Viewer", "Reports Viewer", "အစီရင်ခံစာ ကြည့်ရန်");
            AddTranslation("Stock Adjustment", "Stock Adjustment", "စတော့ညှိမှု");
            AddTranslation("Stock Issue", "Stock Issue", "စတော့ထုတ်ပေးမှု");
            AddTranslation("Stock Movement", "Stock Movement", "စတော့ရွေ့ပြောင်းမှု");
            AddTranslation("Stock adjustment", "Stock adjustment", "စတော့ညှိမှု");
            AddTranslation("Stock issue", "Stock issue", "စတော့ထုတ်ပေးမှု");
            AddTranslation("Stock receive", "Stock receive", "စတော့လက်ခံမှု");
            AddTranslation("Manager Approval", "Manager Approval", "Manager အတည်ပြုချက်");
            AddTranslation("Change due", "Change due", "ပြန်အမ်းရမည့်ငွေ");
            AddTranslation("Discount %", "Discount %", "လျှော့စျေး %");
            AddTranslation("Quick Cash", "Quick Cash", "အမြန်ငွေသား");
            AddTranslation("Redeem pts", "Redeem pts", "သုံးမည့် အမှတ်");
            AddTranslation("Tendered", "Tendered", "ပေးသောငွေ");
            AddTranslation("As of", "As of", "အချိန်အထိ");
            AddTranslation("Report", "Report", "အစီရင်ခံစာ");
            AddTranslation("Test Scan", "Test Scan", "Scan စမ်းသပ်ရန်");
            AddTranslation("Loyalty", "Loyalty", "Loyalty အမှတ်");
            AddTranslation("Please sign in to continue", "Please sign in to continue", "ဆက်လုပ်ရန် ဝင်ရောက်ပါ");
            AddTranslation("Enter your current and new password", "Enter your current and new password", "လက်ရှိစကားဝှက်နှင့် စကားဝှက်အသစ် ထည့်ပါ");
            AddTranslation("Create your admin account to finish setup", "Create your admin account to finish setup", "Setup ပြီးရန် Admin အကောင့် ဖန်တီးပါ");
            AddTranslation("Register your business to get started", "Register your business to get started", "စတင်ရန် လုပ်ငန်း မှတ်ပုံတင်ပါ");
            AddTranslation("No license key needed. This device will be registered automatically.", "No license key needed. This device will be registered automatically.", "License key မလိုပါ။ ဒီစက်ကို အလိုအလျောက် မှတ်ပုံတင်ပါမည်။");
            AddTranslation("This account has full access. Keep the password safe — you will use it to log in.", "This account has full access. Keep the password safe — you will use it to log in.", "ဒီအကောင့်က အပြည့်အဝ သုံးနိုင်ပါတယ်။ စကားဝှက်ကို လုံခြုံစွာ သိမ်းပါ။");
            AddTranslation("Use PIN instead of password", "Use PIN instead of password", "စကားဝှက်အစား PIN သုံးမည်");
            AddTranslation("Enter verification code", "Enter verification code", "အတည်ပြုကုဒ် ထည့်ပါ");
            AddTranslation("Select a user and set a new password", "Select a user and set a new password", "အသုံးပြုသူ ရွေးပြီး စကားဝှက်အသစ် သတ်မှတ်ပါ");
            AddTranslation("Select a user", "Select a user", "အသုံးပြုသူ ရွေးပါ");
            AddTranslation("Select a report. Template reports open in print preview.", "Select a report. Template reports open in print preview.", "အစီရင်ခံစာ ရွေးပါ။ Template အစီရင်ခံစာများ print preview တွင် ပွင့်ပါမည်။");
            AddTranslation("No records yet.\nUse New to add the first one, or clear the filters.", "No records yet.\nUse New to add the first one, or clear the filters.", "မှတ်တမ်း မရှိသေးပါ။\nအသစ် ထည့်ပါ သို့မဟုတ် စစ်ထုတ်မှု ရှင်းပါ။");
            AddTranslation("Type product name or SKU...", "Type product name or SKU...", "ပစ္စည်းအမည် သို့မဟုတ် SKU ရိုက်ပါ...");
            AddTranslation("Type product...", "Type product...", "ပစ္စည်း ရိုက်ပါ...");
            AddTranslation("Select location (optional)...", "Select location (optional)...", "တည်နေရာ ရွေးပါ (မထည့်လည်းရသည်)...");
            AddTranslation("Search...", "Search...", "ရှာဖွေပါ...");
            AddTranslation("Loading...", "Loading...", "ဖွင့်နေပါသည်...");
            AddTranslation("Loading…", "Loading…", "ဖွင့်နေပါသည်…");
            AddTranslation("Checking…", "Checking…", "စစ်ဆေးနေပါသည်…");
            AddTranslation("Creating…", "Creating…", "ဖန်တီးနေပါသည်…");
            AddTranslation("Registering…", "Registering…", "မှတ်ပုံတင်နေပါသည်…");
            AddTranslation("Signing in…", "Signing in…", "ဝင်ရောက်နေပါသည်…");
            AddTranslation("Testing connection...", "Testing connection...", "ချိတ်ဆက်မှု စမ်းသပ်နေပါသည်...");
            AddTranslation("Ready.", "Ready.", "အသင့်ဖြစ်ပါပြီ။");
            AddTranslation("Scanner settings saved.", "Scanner settings saved.", "Scanner ဆက်တင် သိမ်းပြီးပါပြီ။");
            AddTranslation("Click here, then scan a barcode…", "Click here, then scan a barcode…", "ဒီမှာ နှိပ်ပြီး ဘားကုဒ် scan လုပ်ပါ…");
            AddTranslation("Not detected as a scan (typed too slowly, too short, or prefix/suffix mismatch).", "Not detected as a scan (typed too slowly, too short, or prefix/suffix mismatch).", "Scan အဖြစ် မသိပါ (ရိုက်တာ နှေးလွန်းသည်၊ တိုလွန်းသည် သို့မဟုတ် prefix/suffix မကိုက်ပါ)။");
            AddTranslation("Barcode scanner settings, ESC/POS receipt routing and cash drawer", "Barcode scanner settings, ESC/POS receipt routing and cash drawer", "ဘားကုဒ် scanner ဆက်တင်၊ ESC/POS ပြေစာလမ်းကြောင်းနှင့် ငွေအံဆွဲ");
            AddTranslation("Printer name, paper width, copies, auto-cut and drawer ", "Printer name, paper width, copies, auto-cut and drawer ", "ပရင်တာအမည်၊ စာရွက်အကျယ်၊ မိတ္တူ၊ auto-cut နှင့် ငွေအံဆွဲ");
            AddTranslation("Activation code is shown once - copy it before leaving this page.", "Activation code is shown once - copy it before leaving this page.", "Activation code ကို တစ်ကြိမ်သာ ပြပါသည် - ဒီစာမျက်နှာက မထွက်ခင် ကူးယူပါ။");
            AddTranslation("File is empty or has only a header.", "File is empty or has only a header.", "ဖိုင် ဗလာဖြစ်နေသည် သို့မဟုတ် header သာ ရှိသည်။");
            AddTranslation("Add at least one tender.", "Add at least one tender.", "ငွေပေးချေမှု အနည်းဆုံး တစ်ခု ထည့်ပါ။");
            AddTranslation("No financial data in the selected range.", "No financial data in the selected range.", "ရွေးထားသော အပိုင်းတွင် ဘဏ္ဍာရေးဒေတာ မရှိပါ။");
            AddTranslation("No sales data in the selected range.", "No sales data in the selected range.", "ရွေးထားသော အပိုင်းတွင် အရောင်းဒေတာ မရှိပါ။");
            AddTranslation("No purchase history.", "No purchase history.", "ဝယ်ယူမှုမှတ်တမ်း မရှိပါ။");
            AddTranslation("No sales history.", "No sales history.", "အရောင်းမှတ်တမ်း မရှိပါ။");
            AddTranslation("No parent (top level)", "No parent (top level)", "မိခင်မရှိ (အပေါ်ဆုံးအဆင့်)");
            AddTranslation("No stocktake in progress. Start a new count — expected quantities snapshot current stock.", "No stocktake in progress. Start a new count — expected quantities snapshot current stock.", "စတော့ရေတွက်မှု လုပ်နေတာ မရှိပါ။ အသစ် စပါ။");
            AddTranslation("Stocktake cancelled. Start a new count when ready.", "Stocktake cancelled. Start a new count when ready.", "စတော့ရေတွက်မှု ပယ်ဖျက်ပြီးပါပြီ။ အသင့်ဖြစ်ရင် အသစ် စပါ။");
            AddTranslation("Stocktake completed. Start a new count when ready.", "Stocktake completed. Start a new count when ready.", "စတော့ရေတွက်မှု ပြီးပါပြီ။ အသင့်ဖြစ်ရင် အသစ် စပါ။");
            AddTranslation("Sign in to manage a cash shift.", "Sign in to manage a cash shift.", "ငွေသိမ်းအလှည့် စီမံရန် ဝင်ရောက်ပါ။");
            AddTranslation("Loading shift…", "Loading shift…", "အလှည့် ဖွင့်နေပါသည်…");
            AddTranslation("Press \"Test Connection\" to verify the database connection.", "Press \"Test Connection\" to verify the database connection.", "ဒေတာဘေ့စ်ချိတ်ဆက်မှု စစ်ရန် \"ချိတ်ဆက်မှု စမ်းသပ်မည်\" ကို နှိပ်ပါ။");
            AddTranslation("Tender mix from split-tender payment rows + takings per terminal.", "Tender mix from split-tender payment rows + takings per terminal.", "ခွဲပေးချေမှုအမျိုးအစားများနှင့် terminal အလိုက် ရငွေ။");
            AddTranslation("Are you sure you want to logout?", "Are you sure you want to logout?", "ထွက်မှာ သေချာလား?");
            AddTranslation("Post this journal voucher?", "Post this journal voucher?", "ဒီဂျာနယ်ဘောင်ချာကို post လုပ်မလား?");
            AddTranslation("Void this journal voucher?", "Void this journal voucher?", "ဒီဂျာနယ်ဘောင်ချာကို ဖျက်သိမ်းမလား?");
            AddTranslation("Restore from the latest backup for this setting? This will overwrite current data.", "Restore from the latest backup for this setting? This will overwrite current data.", "နောက်ဆုံး အရန်သိမ်းမှုကနေ ပြန်ယူမလား? လက်ရှိဒေတာ အစားထိုးခံရပါမည်။");
            AddTranslation("A journal voucher must have at least 2 lines.", "A journal voucher must have at least 2 lines.", "ဂျာနယ်ဘောင်ချာတွင် အနည်းဆုံး ၂ ကြောင်း ရှိရပါမည်။");
            AddTranslation("A line cannot have both Debit and Credit.", "A line cannot have both Debit and Credit.", "တစ်ကြောင်းတွင် Debit နှင့် Credit နှစ်ခုလုံး မရှိနိုင်ပါ။");
            AddTranslation("Account code is required on every line.", "Account code is required on every line.", "ကြောင်းတိုင်းတွင် အကောင့်ကုဒ် လိုအပ်ပါသည်။");
            AddTranslation("Add detail functionality to be implemented.", "Add detail functionality to be implemented.", "အသေးစိတ်ထည့်သွင်းမှု မလုပ်ရသေးပါ။");
            AddTranslation("Company code, shop name, admin username and password are required.", "Company code, shop name, admin username and password are required.", "ကုမ္ပဏီကုဒ်၊ ဆိုင်အမည်၊ Admin အမည်နှင့် စကားဝှက် လိုအပ်ပါသည်။");
            AddTranslation("Debit and Credit cannot be negative.", "Debit and Credit cannot be negative.", "Debit နှင့် Credit အနုတ်မဖြစ်နိုင်ပါ။");
            AddTranslation("Debit and Credit totals must balance.", "Debit and Credit totals must balance.", "Debit နှင့် Credit စုစုပေါင်း ညီရပါမည်။");
            AddTranslation("Each line must have either Debit or Credit.", "Each line must have either Debit or Credit.", "ကြောင်းတိုင်းတွင် Debit သို့မဟုတ် Credit ရှိရပါမည်။");
            AddTranslation("From and To locations must differ.", "From and To locations must differ.", "မှ တည်နေရာနှင့် သို့ တည်နေရာ မတူရပါ။");
            AddTranslation("From date must be before To date.", "From date must be before To date.", "စတင်ရက်သည် ပြီးဆုံးရက်ထက် စောရပါမည်။");
            AddTranslation("From location required.", "From location required.", "မှ တည်နေရာ လိုအပ်ပါသည်။");
            AddTranslation("Only Draft vouchers can be deleted.", "Only Draft vouchers can be deleted.", "Draft ဘောင်ချာများကိုသာ ဖျက်နိုင်ပါသည်။");
            AddTranslation("Only Draft vouchers can be edited.", "Only Draft vouchers can be edited.", "Draft ဘောင်ချာများကိုသာ ပြင်နိုင်ပါသည်။");
            AddTranslation("Only Draft vouchers can be posted.", "Only Draft vouchers can be posted.", "Draft ဘောင်ချာများကိုသာ post လုပ်နိုင်ပါသည်။");
            AddTranslation("PIN service is not available.", "PIN service is not available.", "PIN service မရနိုင်ပါ။");
            AddTranslation("Product service not available.", "Product service not available.", "ပစ္စည်း service မရနိုင်ပါ။");
            AddTranslation("Select a tenant in the list first.", "Select a tenant in the list first.", "စာရင်းထဲက Tenant ကို အရင် ရွေးပါ။");
            AddTranslation("Service not available.", "Service not available.", "Service မရနိုင်ပါ။");
            AddTranslation("To location required.", "To location required.", "သို့ တည်နေရာ လိုအပ်ပါသည်။");
            AddTranslation("Transfer services not available.", "Transfer services not available.", "လွှဲပြောင်း service မရနိုင်ပါ။");
            AddTranslation("Username in the dialog must match the selected user.", "Username in the dialog must match the selected user.", "Dialog ထဲက အမည်သည် ရွေးထားသော အသုံးပြုသူနှင့် ကိုက်ရပါမည်။");
            AddTranslation("Voucher is already voided.", "Voucher is already voided.", "ဘောင်ချာ ဖျက်သိမ်းပြီးသားပါ။");
            AddTranslation("Voucher not found.", "Voucher not found.", "ဘောင်ချာ မတွေ့ပါ။");
            AddTranslation("Counts saved. You can leave and resume this stocktake later.", "Counts saved. You can leave and resume this stocktake later.", "ရေတွက်ထားတာ သိမ်းပြီးပါပြီ။ နောက်မှ ဆက်လုပ်နိုင်ပါသည်။");
            AddTranslation("Customer outstanding saved successfully.", "Customer outstanding saved successfully.", "ဖောက်သည် ရရန်ကျန် သိမ်းပြီးပါပြီ။");
            AddTranslation("Customer outstanding updated successfully.", "Customer outstanding updated successfully.", "ဖောက်သည် ရရန်ကျန် ပြင်ပြီးပါပြီ။");
            AddTranslation("Draft saved successfully.", "Draft saved successfully.", "မူကြမ်း သိမ်းပြီးပါပြီ။");
            AddTranslation("Draft updated successfully.", "Draft updated successfully.", "မူကြမ်း ပြင်ပြီးပါပြီ။");
            AddTranslation("Load the report first.", "Load the report first.", "အစီရင်ခံစာကို အရင် ဖွင့်ပါ။");
            AddTranslation("No active products to count.", "No active products to count.", "ရေတွက်ရန် အသုံးပြုနေသော ပစ္စည်း မရှိပါ။");
            AddTranslation("No backup history yet.", "No backup history yet.", "အရန်သိမ်းမှတ်တမ်း မရှိသေးပါ။");
            AddTranslation("No customers to import.", "No customers to import.", "တင်သွင်းရန် ဖောက်သည် မရှိပါ။");
            AddTranslation("No data to export.", "No data to export.", "ထုတ်ယူရန် ဒေတာ မရှိပါ။");
            AddTranslation("No drafts available to resume.", "No drafts available to resume.", "ဆက်လုပ်ရန် မူကြမ်း မရှိပါ။");
            AddTranslation("No migration history yet.", "No migration history yet.", "ဒေတာပြောင်းရွှေ့မှတ်တမ်း မရှိသေးပါ။");
            AddTranslation("No products found.", "No products found.", "ပစ္စည်း မတွေ့ပါ။");
            AddTranslation("No sale to print.", "No sale to print.", "ပရင့်ထုတ်ရန် အရောင်း မရှိပါ။");
            AddTranslation("No suppliers to import.", "No suppliers to import.", "တင်သွင်းရန် ပေးသွင်းသူ မရှိပါ။");
            AddTranslation("Please add at least one line item.", "Please add at least one line item.", "အနည်းဆုံး တစ်ကြောင်း ထည့်ပါ။");
            AddTranslation("Please add at least one product line before holding.", "Please add at least one product line before holding.", "မဆိုင်းထားခင် ပစ္စည်း အနည်းဆုံး တစ်ကြောင်း ထည့်ပါ။");
            AddTranslation("Please add at least one product line before resuming.", "Please add at least one product line before resuming.", "မဆက်လုပ်ခင် ပစ္စည်း အနည်းဆုံး တစ်ကြောင်း ထည့်ပါ။");
            AddTranslation("Please add at least one product line first.", "Please add at least one product line first.", "ပစ္စည်း အနည်းဆုံး တစ်ကြောင်း အရင် ထည့်ပါ။");
            AddTranslation("Please add at least one product line.", "Please add at least one product line.", "ပစ္စည်း အနည်းဆုံး တစ်ကြောင်း ထည့်ပါ။");
            AddTranslation("Please enter a product name or SKU to search.", "Please enter a product name or SKU to search.", "ရှာရန် ပစ္စည်းအမည် သို့မဟုတ် SKU ထည့်ပါ။");
            AddTranslation("Please select a customer before holding.", "Please select a customer before holding.", "မဆိုင်းထားခင် ဖောက်သည် ရွေးပါ။");
            AddTranslation("Please select a customer before printing.", "Please select a customer before printing.", "မပရင့်ထုတ်ခင် ဖောက်သည် ရွေးပါ။");
            AddTranslation("Please select a customer.", "Please select a customer.", "ဖောက်သည် ရွေးပါ။");
            AddTranslation("Please select a date.", "Please select a date.", "ရက်စွဲ ရွေးပါ။");
            AddTranslation("Please select a location.", "Please select a location.", "တည်နေရာ ရွေးပါ။");
            AddTranslation("Please select a movement type.", "Please select a movement type.", "ရွေ့ပြောင်းမှုအမျိုးအစား ရွေးပါ။");
            AddTranslation("Please select a product.", "Please select a product.", "ပစ္စည်း ရွေးပါ။");
            AddTranslation("Please select a sale to print.", "Please select a sale to print.", "ပရင့်ထုတ်ရန် အရောင်း ရွေးပါ။");
            AddTranslation("Please select a sale to void.", "Please select a sale to void.", "ဖျက်သိမ်းရန် အရောင်း ရွေးပါ။");
            AddTranslation("Please select a supplier for Receive movements.", "Please select a supplier for Receive movements.", "Receive ရွေ့ပြောင်းမှုအတွက် ပေးသွင်းသူ ရွေးပါ။");
            AddTranslation("Please select a user first.", "Please select a user first.", "အသုံးပြုသူကို အရင် ရွေးပါ။");
            AddTranslation("Price changes are recorded from the product edit screen.", "Price changes are recorded from the product edit screen.", "ဈေးပြောင်းလဲမှုများကို ပစ္စည်းပြင်ဆင်မျက်နှာပြင်က မှတ်တမ်းတင်ပါသည်။");
            AddTranslation("Price history is an audit register and cannot be deleted.", "Price history is an audit register and cannot be deleted.", "ဈေးမှတ်တမ်းသည် စစ်ဆေးမှတ်တမ်းဖြစ်ပြီး ဖျက်၍ မရပါ။");
            AddTranslation("Price history is an audit register and cannot be edited.", "Price history is an audit register and cannot be edited.", "ဈေးမှတ်တမ်းသည် စစ်ဆေးမှတ်တမ်းဖြစ်ပြီး ပြင်၍ မရပါ။");
            AddTranslation("Product deactivated.", "Product deactivated.", "ပစ္စည်း ပိတ်ပြီးပါပြီ။");
            AddTranslation("Refund cancelled — manager approval is required.", "Refund cancelled — manager approval is required.", "ငွေပြန်အမ်းမှု ပယ်ဖျက်ပြီးပါပြီ — Manager အတည်ပြုချက် လိုအပ်ပါသည်။");
            AddTranslation("Refund edit cancelled — manager approval is required.", "Refund edit cancelled — manager approval is required.", "ငွေပြန်အမ်းမှု ပြင်ဆင်ခြင်း ပယ်ဖျက်ပြီးပါပြီ — Manager အတည်ပြုချက် လိုအပ်ပါသည်။");
            AddTranslation("Sale cancelled — manager approval is required for discount over 10%.", "Sale cancelled — manager approval is required for discount over 10%.", "အရောင်း ပယ်ဖျက်ပြီးပါပြီ — 10% ထက်ကျော်သော လျှော့စျေးအတွက် Manager အတည်ပြုချက် လိုအပ်ပါသည်။");
            AddTranslation("Sale cancelled — manager approval is required for price override.", "Sale cancelled — manager approval is required for price override.", "အရောင်း ပယ်ဖျက်ပြီးပါပြီ — ဈေးပြောင်းရန်အတွက် Manager အတည်ပြုချက် လိုအပ်ပါသည်။");
            AddTranslation("Select a product first.", "Select a product first.", "ပစ္စည်းကို အရင် ရွေးပါ။");
            AddTranslation("Select a report first. Template reports print from their preview dialog.", "Select a report first. Template reports print from their preview dialog.", "အစီရင်ခံစာကို အရင် ရွေးပါ။");
            AddTranslation("Select a report first.", "Select a report first.", "အစီရင်ခံစာကို အရင် ရွေးပါ။");
            AddTranslation("Select a transfer first.", "Select a transfer first.", "လွှဲပြောင်းမှုကို အရင် ရွေးပါ။");
            AddTranslation("Serial status changes go through stock movement, transfer and warranty workflows.", "Serial status changes go through stock movement, transfer and warranty workflows.", "Serial အခြေအနေ ပြောင်းလဲမှုများကို စတော့ရွေ့ပြောင်း၊ လွှဲပြောင်းနှင့် အာမခံလုပ်ငန်းစဉ်များဖြင့် လုပ်ရပါသည်။");
            AddTranslation("Serials are generated by stock receipts and stock movements.", "Serials are generated by stock receipts and stock movements.", "Serial များကို စတော့လက်ခံမှုနှင့် ရွေ့ပြောင်းမှုများက ထုတ်ပေးပါသည်။");
            AddTranslation("Serials are retired through stock movements, never deleted.", "Serials are retired through stock movements, never deleted.", "Serial များကို စတော့ရွေ့ပြောင်းမှုဖြင့် ပိတ်ပြီး ဘယ်တော့မှ မဖျက်ပါ။");
            AddTranslation("Supplier outstanding saved successfully.", "Supplier outstanding saved successfully.", "ပေးသွင်းသူ ရရန်ကျန် သိမ်းပြီးပါပြီ။");
            AddTranslation("Supplier outstanding updated successfully.", "Supplier outstanding updated successfully.", "ပေးသွင်းသူ ရရန်ကျန် ပြင်ပြီးပါပြီ။");
            AddTranslation("This sale is already voided.", "This sale is already voided.", "ဒီအရောင်း ဖျက်သိမ်းပြီးသားပါ။");
            AddTranslation("Void cancelled - no reason provided.", "Void cancelled - no reason provided.", "ဖျက်သိမ်းမှု ပယ်ဖျက်ပြီးပါပြီ - အကြောင်းပြချက် မပေးထားပါ။");
            AddTranslation("Void cancelled — manager approval is required.", "Void cancelled — manager approval is required.", "ဖျက်သိမ်းမှု ပယ်ဖျက်ပြီးပါပြီ — Manager အတည်ပြုချက် လိုအပ်ပါသည်။");
            AddTranslation("From date cannot be after To date.", "From date cannot be after To date.", "စတင်ရက်သည် ပြီးဆုံးရက်ထက် နောက်မကျနိုင်ပါ။");
            AddTranslation("Please enter a code/number.", "Please enter a code/number.", "ကုဒ်/နံပါတ် ထည့်ပါ။");
            AddTranslation("Please select an entity.", "Please select an entity.", "အရာတစ်ခု ရွေးပါ။");
            AddTranslation("ShowingRecords", "Showing {0} record(s)", "မှတ်တမ်း {0} ခု ပြထားပါသည်");
            AddTranslation("Switch UI language", "Switch UI language", "UI ဘာသာစကား ပြောင်းမည်");
            AddTranslation("Set tendered amount", "Set tendered amount", "ပေးသောငွေ သတ်မှတ်မည်");
            AddTranslation("Tender the exact total", "Tender the exact total", "စုစုပေါင်း အတိအကျ ပေးမည်");

            // Lookup prompts (NullText)
            AddTranslation("Select a user...", "Select a user...", "အသုံးပြုသူ ရွေးချယ်ပါ...");
            AddTranslation("Select company...", "Select company...", "ကုမ္ပဏီ ရွေးချယ်ပါ...");
            AddTranslation("Select customer...", "Select customer...", "ဖောက်သည် ရွေးချယ်ပါ...");
            AddTranslation("Select expense type...", "Select expense type...", "ကုန်ကျစရိတ်အမျိုးအစား ရွေးချယ်ပါ...");
            AddTranslation("Select location...", "Select location...", "တည်နေရာ ရွေးချယ်ပါ...");
            AddTranslation("Select method...", "Select method...", "နည်းလမ်း ရွေးချယ်ပါ...");
            AddTranslation("Select month...", "Select month...", "လ ရွေးချယ်ပါ...");
            AddTranslation("Select payment type...", "Select payment type...", "ငွေပေးချေမှုအမျိုးအစား ရွေးချယ်ပါ...");
            AddTranslation("Select product...", "Select product...", "ပစ္စည်း ရွေးချယ်ပါ...");
            AddTranslation("Select purchase...", "Select purchase...", "ဝယ်ယူမှု ရွေးချယ်ပါ...");
            AddTranslation("Select sale...", "Select sale...", "အရောင်း ရွေးချယ်ပါ...");
            AddTranslation("Select supplier...", "Select supplier...", "ပေးသွင်းသူ ရွေးချယ်ပါ...");
            AddTranslation("Select type...", "Select type...", "အမျိုးအစား ရွေးချယ်ပါ...");
            AddTranslation("Select user...", "Select user...", "အသုံးပြုသူ ရွေးချယ်ပါ...");
        }

        private void AddTranslation(string key, string en, string my)
        {
            _translations[key] = new Dictionary<LanguageType, string>
            {
                { LanguageType.English, en },
                { LanguageType.Myanmar, my }
            };
        }
    }
}
