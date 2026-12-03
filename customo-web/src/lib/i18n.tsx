"use client";
import { createContext, useCallback, useContext, useEffect, useSyncExternalStore } from "react";

// Customer screens in English or Filipino. Keys are the English text, so a missing translation shows English.
// {name} placeholders are filled from the second argument of t().
export type Lang = "en" | "fil";

const FIL: Record<string, string> = {
  // Start
  "Welcome! How are you eating today?": "Maligayang pagdating! Saan kayo kakain ngayon?",
  "Dine in": "Dine in",
  "Eat here at a table": "Dito kakain sa mesa",
  "Take out": "Take out",
  "Pack it to go": "Ipapabalot",
  "Back": "Bumalik",
  "Dine in. Which table are you at?": "Dine in. Anong numero ng mesa ninyo?",
  "Taken": "May nakaupo",
  "Start ordering": "Magsimulang umorder",
  "Loading tables…": "Kinukuha ang mga mesa…",
  "Can't reach the server. Retrying…": "Hindi makakonekta sa server. Sinusubukan ulit…",
  "Can't reach the server. Please try again.": "Hindi makakonekta sa server. Pakisubukan ulit.",
  "Table {n} was just taken. Please pick another.": "May kumuha na sa Mesa {n}. Pumili po ng iba.",
  "Taken tables are greyed out. Next, you can tell us about any food allergies.": "Kulay abo ang mga mesang may nakaupo na. Susunod, puwede ninyong sabihin ang inyong mga allergy.",
  "Table {n}": "Mesa {n}",
  "Take-out": "Take-out",
  "No table": "Walang mesa",
  "Choose dine-in or take-out first.": "Pumili muna kung dine-in o take-out.",
  "Start an order": "Magsimulang umorder",
  // Allergies
  "Any food allergies?": "May allergy ba kayo sa pagkain?",
  "Tap all that apply. We will warn you on dishes and tell the kitchen.": "Pindutin lahat ng tugma. Babalaan namin kayo sa mga pagkain at sasabihan ang kusina.",
  "Selected: {list}": "Napili: {list}",
  "No allergies selected": "Walang napiling allergy",
  "Other allergies or dietary needs": "Iba pang allergy o pangangailangan sa pagkain",
  "(optional)": "(hindi kailangan)",
  "For example: allergic to mushrooms, no pork, very mild please": "Halimbawa: allergic sa kabute, bawal ang baboy, hindi maanghang",
  "The kitchen sees this note and must confirm it before cooking.": "Makikita ito ng kusina at kailangan nila itong kumpirmahin bago magluto.",
  "I have no allergies": "Wala akong allergy",
  "Continue to menu": "Tumuloy sa menu",
  "You can change this anytime from the menu.": "Puwede ninyo itong baguhin anumang oras sa menu.",
  // Menu
  "All": "Lahat", "Mains": "Ulam", "Sides": "Pangsamahan", "Desserts": "Panghimagas", "Drinks": "Inumin",
  "My allergies": "Aking mga allergy",
  "None": "Wala",
  "Change": "Baguhin",
  "Note: {note}": "Paalala: {note}",
  "We can't reach the menu. Make sure the API is running.": "Hindi makuha ang menu. Pakitawag ang staff.",
  "Try again": "Subukan ulit",
  "Loading the menu…": "Kinukuha ang menu…",
  "Sold out": "Ubos na",
  "Contains: {list}": "May: {list}",
  "No common allergens": "Walang karaniwang allergen",
  "Contains {list}. Matches your allergy.": "May {list}. Tugma sa allergy ninyo.",
  "No flagged allergens": "Walang tugmang allergen",
  "Customize and add": "I-customize at idagdag",
  "Your order": "Inyong order",
  "Pick a dish to start your order.": "Pumili ng pagkain para magsimula.",
  "No {name}": "Walang {name}",
  "Total": "Kabuuan",
  "Review order": "Tingnan ang order",
  "Remove": "Tanggalin",
  "Sold out. Please remove it.": "Ubos na. Pakitanggal po.",
  "{list} sold out. Please remove and add it again.": "Ubos na ang {list}. Pakitanggal at idagdag ulit.",
  "Call a waiter": "Tumawag ng waiter",
  "A waiter is on the way.": "Papunta na ang waiter.",
  // Dialogs
  "This dish matches your allergy": "Tugma ang pagkaing ito sa allergy ninyo",
  "Contains {list}, which is on your allergy list.": "May {list} ito, na nasa listahan ng allergy ninyo.",
  "The kitchen will be told about your allergies either way.": "Sasabihan pa rin ang kusina tungkol sa allergy ninyo.",
  "Remove {list} and add": "Tanggalin ang {list} at idagdag",
  "Choose another dish": "Pumili ng ibang pagkain",
  "Add anyway": "Idagdag pa rin",
  "Close": "Isara",
  "Still contains {list}, which matches your allergies.": "May {list} pa rin, na tugma sa allergy ninyo.",
  "No flagged allergens for you": "Walang tugmang allergen para sa inyo",
  "Ingredients": "Mga sangkap",
  "Tap an ingredient to leave it out.": "Pindutin ang sangkap para tanggalin.",
  "(sold out)": "(ubos na)",
  "(required)": "(kailangan)",
  "For severe allergies, please also tell your server.": "Kung malala ang allergy, pakisabi rin sa waiter.",
  "Size": "Laki", "Extras": "Dagdag", "Swap": "Palit",
  "Less": "Bawasan", "More": "Dagdagan",
  "Add to order · {price}": "Idagdag · {price}",
  "{list} just sold out. Tap it to leave it out, then add.": "Kauubos lang ng {list}. Pindutin para tanggalin, saka idagdag.",
  "Sorry, {name} just sold out.": "Paumanhin, kauubos lang ng {name}.",
  // Review
  "Review your order": "Tingnan ang inyong order",
  "Your order is empty.": "Wala pang laman ang order ninyo.",
  "Back to the menu": "Bumalik sa menu",
  "Note for the kitchen:": "Paalala sa kusina:",
  "{n} item matches your allergies. Please check before confirming.": "{n} pagkain ang tugma sa allergy ninyo. Pakisuri bago kumpirmahin.",
  "{n} items match your allergies. Please check before confirming.": "{n} pagkain ang tugma sa allergy ninyo. Pakisuri bago kumpirmahin.",
  "Pick my table again": "Piliin ulit ang mesa ko",
  "Sending…": "Ipinapadala…",
  "Confirm order": "Kumpirmahin ang order",
  "Back to menu": "Bumalik sa menu",
  "We couldn't send your order. Check the connection and try again.": "Hindi naipadala ang order. Pakisuri ang koneksyon at subukan ulit.",
  // Confirmed
  "Order sent to the kitchen": "Naipadala na sa kusina",
  "Take-out · your order number": "Take-out · numero ng order ninyo",
  "We'll call this number when it's packed.": "Tatawagin namin ang numerong ito kapag handa na.",
  "Order #{id} · Table {table}": "Order #{id} · Mesa {table}",
  "Allergies sent to the kitchen:": "Allergy na ipinaalam sa kusina:",
  "Your note:": "Paalala ninyo:",
  "A cook confirms your allergies before your food is finished.": "Kukumpirmahin ng kusinero ang allergy ninyo bago matapos ang pagkain.",
  "Order more (gets a new number)": "Umorder pa (bagong numero)",
  "Order more for Table {n}": "Umorder pa para sa Mesa {n}",
  "Back to start (new order)": "Bumalik sa simula (bagong order)",
  "Your orders": "Inyong mga order",
  "Received": "Natanggap", "Cooking": "Niluluto", "Ready": "Handa na", "Served": "Naihain", "Picked up": "Nakuha na", "Cancelled": "Kinansela",
  "Ready for pickup!": "Handa nang kunin!",
  "Cancel order": "Kanselahin",
  "Cancel this order?": "Kanselahin ang order na ito?",
  "Yes, cancel": "Oo, kanselahin",
  "Keep it": "Huwag",
  "Ask for the bill": "Hingin ang bill",
  "The bill is on the way.": "Papunta na ang bill.",
  "Paid": "Bayad na",
  // Languages
  "English": "English",
  "Filipino": "Filipino",
};

// Allergen names as the API sends them (English) -> what the customer sees
const ALLERGEN_FIL: Record<string, string> = {
  Peanuts: "Mani", "Tree nuts": "Ibang nuts (kasoy, almond)", Milk: "Gatas", Egg: "Itlog", Wheat: "Trigo (harina)",
  Soy: "Soya", Fish: "Isda", Shrimp: "Hipon", Shellfish: "Shellfish (tahong, alimango)", Sesame: "Linga",
};

type Vars = Record<string, string | number>;
const fill = (s: string, vars?: Vars) => (vars ? s.replace(/\{(\w+)\}/g, (_, k) => String(vars[k] ?? `{${k}}`)) : s);

// The language is kept on the device (not per customer), so a tablet set to Filipino stays in Filipino
const KEY = "customo-lang";
const Ctx = createContext<{ lang: Lang; setLang: (l: Lang) => void }>({ lang: "en", setLang: () => {} });
const listeners = new Set<() => void>();
const readLang = (): Lang => { try { return localStorage.getItem(KEY) === "fil" ? "fil" : "en"; } catch { return "en"; } };
const subscribe = (l: () => void) => { listeners.add(l); return () => { listeners.delete(l); }; };

export function LangProvider({ children }: { children: React.ReactNode }) {
  const lang = useSyncExternalStore(subscribe, readLang, () => "en" as Lang);
  useEffect(() => { document.documentElement.lang = lang === "fil" ? "fil" : "en"; }, [lang]);
  const setLang = useCallback((l: Lang) => {
    try { localStorage.setItem(KEY, l); } catch { /* storage blocked */ }
    listeners.forEach((f) => f());
  }, []);
  return <Ctx.Provider value={{ lang, setLang }}>{children}</Ctx.Provider>;
}

export function useT() {
  const { lang } = useContext(Ctx);
  const t = useCallback((s: string, vars?: Vars) => fill(lang === "fil" ? FIL[s] ?? s : s, vars), [lang]);
  // An allergen name for display
  const ta = useCallback((a: string) => (lang === "fil" ? ALLERGEN_FIL[a] ?? a : a), [lang]);
  const list = useCallback((items: string[]) => items.map(ta).join(", ").toLowerCase(), [ta]);
  return { t, ta, list, lang };
}

export function LangToggle({ className = "" }: { className?: string }) {
  const { lang, setLang } = useContext(Ctx);
  return (
    <div role="group" aria-label="Language" className={`inline-flex rounded-full border border-[#CDBFAE] bg-white p-1 ${className}`}>
      {(["en", "fil"] as const).map((l) => (
        <button key={l} aria-pressed={lang === l} onClick={() => setLang(l)}
          className={`h-9 cursor-pointer rounded-full px-4 text-sm font-bold ${lang === l ? "bg-ink text-cream" : "text-mute"}`}>
          {l === "en" ? "English" : "Filipino"}
        </button>
      ))}
    </div>
  );
}
