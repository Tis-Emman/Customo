"use client";
import { useEffect, useState } from "react";
import Image from "next/image";
import Link from "next/link";
import { BellRing, ChevronLeft } from "lucide-react";
import { callStaff, TableCall } from "@/lib/api";
import { LangToggle, useT } from "@/lib/i18n";
import { canOrder, useStore, where } from "@/lib/store";

// back: where the "Back" button goes (leave it out to hide the button)
export default function Header({ back }: { back?: string }) {
  const { s } = useStore();
  const { t } = useT();
  return (
    <header className="mx-auto flex max-w-7xl flex-wrap items-center justify-between gap-3 px-6 pt-4">
      <div className="flex items-center gap-3">
        {back && <BackButton href={back} />}
        <Image src="/logo.png" alt="" width={56} height={56} className="rounded-full" />
        <span className="font-display text-3xl font-bold text-tomato">Customo</span>
      </div>
      <div className="flex flex-wrap items-center gap-2">
        <LangToggle />
        {s.mode === "DineIn" && <CallButton kind="Waiter" />}
        <span className="rounded-full bg-ink px-5 py-2 font-bold text-cream">{where(s, t)}</span>
      </div>
    </header>
  );
}

// Ask staff to come to the table (needs the table this tablet holds). Shows a short confirmation after.
export function CallButton({ kind, className = "btn h-11" }: { kind: TableCall; className?: string }) {
  const { s } = useStore();
  const { t } = useT();
  const [sent, setSent] = useState(false);
  const [failed, setFailed] = useState(false);
  useEffect(() => {
    if (!sent) return;
    const timer = setTimeout(() => setSent(false), 8000);
    return () => clearTimeout(timer);
  }, [sent]);
  if (s.mode !== "DineIn" || !s.tableToken) return null;
  const call = async () => {
    setFailed(false);
    try { await callStaff(s.table, s.tableToken!, kind); setSent(true); }
    catch { setFailed(true); }
  };
  if (sent) {
    return <span role="status" className="rounded-full bg-leaf px-4 py-2 font-bold text-white">{t(kind === "Bill" ? "The bill is on the way." : "A waiter is on the way.")}</span>;
  }
  return (
    <button onClick={call} className={`${className} gap-2 font-bold ${failed ? "!border-tomato text-tomato" : ""}`}>
      <BellRing aria-hidden="true" className="h-5 w-5" /> {t(kind === "Bill" ? "Ask for the bill" : "Call a waiter")}
    </button>
  );
}

export function BackButton({ href, label }: { href: string; label?: string }) {
  const { t } = useT();
  const text = label ?? t("Back");
  return (
    <Link href={href} className="btn h-12 gap-1 pr-5 text-lg font-bold" aria-label={text}>
      <ChevronLeft aria-hidden="true" className="h-5 w-5" /> {text}
    </Link>
  );
}

// Pages after the start screen need a dine-in table or take-out. Without one, send the customer to the start.
export function NeedsSession({ children }: { children: React.ReactNode }) {
  const { s, ready } = useStore();
  const { t } = useT();
  if (!ready) return null;
  if (!canOrder(s)) {
    return (
      <main className="flex min-h-screen flex-col items-center justify-center gap-4 p-6 text-center">
        <p className="text-lg text-mute">{t("Choose dine-in or take-out first.")}</p>
        <Link href="/" className="btn btn-primary inline-flex">{t("Start an order")}</Link>
      </main>
    );
  }
  return <>{children}</>;
}
