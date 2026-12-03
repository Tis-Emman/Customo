"use client";
import { useEffect, useState } from "react";
import Link from "next/link";
import { usePathname } from "next/navigation";
import { Delete, Lock } from "lucide-react";
import { ApiError, staffLogin } from "@/lib/api";
import { lockStaff, saveStaff, useStaffToken } from "@/lib/staff";

const LINKS = [
  { href: "/kitchen", label: "Kitchen" },
  { href: "/cashier", label: "Cashier" },
  { href: "/inventory", label: "Inventory" },
  { href: "/admin", label: "Menu" },
  { href: "/reports", label: "Reports" },
];

// Staff pages render only after the staff PIN; customers on a tablet can't open them.
export default function StaffGate({ children }: { children: React.ReactNode }) {
  const token = useStaffToken();
  if (token === undefined) return <main className="min-h-screen bg-[#1E1A16]" />;
  if (!token) return <PinPad />;
  return <>{children}</>;
}

export function StaffNav({ extra }: { extra?: React.ReactNode }) {
  const path = usePathname();
  return (
    <nav className="mb-6 flex flex-wrap items-center gap-2" aria-label="Staff screens">
      {LINKS.map((l) => (
        <Link key={l.href} href={l.href} aria-current={path === l.href ? "page" : undefined}
          className={`flex h-11 items-center rounded-full px-4 font-bold ${path === l.href ? "bg-[#F5EDE0] text-[#1E1A16]" : "bg-[#3A342D] text-[#F5EDE0]"}`}>
          {l.label}
        </Link>
      ))}
      <div className="ml-auto flex items-center gap-2">
        {extra}
        <button onClick={lockStaff} className="flex h-11 cursor-pointer items-center gap-2 rounded-full bg-[#3A342D] px-4 font-bold text-[#F5EDE0]">
          <Lock aria-hidden="true" className="h-4 w-4" /> Lock
        </button>
      </div>
    </nav>
  );
}

function PinPad() {
  const [pin, setPin] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");

  const submit = async (value = pin) => {
    if (!value || busy) return;
    setBusy(true); setError("");
    try {
      const r = await staffLogin(value);
      saveStaff(r.token, r.expiresAt);
    } catch (e) {
      setPin("");
      setError(e instanceof ApiError ? (e.status === 401 ? "Wrong PIN. Try again." : e.message) : "Can't reach the server. Try again.");
    } finally {
      setBusy(false);
    }
  };

  // Typing on a keyboard works too
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      if (/^\d$/.test(e.key)) setPin((p) => (p.length < 12 ? p + e.key : p));
      else if (e.key === "Backspace") setPin((p) => p.slice(0, -1));
      else if (e.key === "Enter") document.getElementById("pin-go")?.click();
    };
    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  }, []);

  const key = "h-16 cursor-pointer rounded-2xl bg-[#3A342D] text-2xl font-bold disabled:opacity-40";
  return (
    <main className="flex min-h-screen items-center justify-center bg-[#1E1A16] p-6 text-[#F5EDE0]">
      <div className="flex w-full max-w-xs flex-col items-center gap-5">
        <Lock aria-hidden="true" className="h-10 w-10 text-[#FBBF24]" />
        <h1 className="font-display text-3xl font-bold">Staff only</h1>
        <p className="text-center text-[#C9BBA6]">Enter the staff PIN to open the kitchen, cashier and other staff screens.</p>
        <div aria-live="polite" aria-label={`${pin.length} digits entered`} className="flex h-8 items-center gap-3">
          {pin.length === 0 ? <span className="text-[#8F806C]">PIN</span> : [...pin].map((_, i) => <span key={i} className="h-4 w-4 rounded-full bg-[#F5EDE0]" />)}
        </div>
        {error && <p role="alert" className="w-full rounded-xl bg-[#7A2E1B] p-3 text-center font-bold">{error}</p>}
        <div className="grid w-full grid-cols-3 gap-3">
          {["1", "2", "3", "4", "5", "6", "7", "8", "9"].map((d) => (
            <button key={d} disabled={busy} className={key} onClick={() => setPin((p) => (p.length < 12 ? p + d : p))}>{d}</button>
          ))}
          <button disabled={busy || !pin} className={key} aria-label="Delete last digit" onClick={() => setPin((p) => p.slice(0, -1))}>
            <Delete aria-hidden="true" className="mx-auto h-6 w-6" />
          </button>
          <button disabled={busy} className={key} onClick={() => setPin((p) => (p.length < 12 ? p + "0" : p))}>0</button>
          <button id="pin-go" disabled={busy || !pin} className={`${key} !bg-[#2F5D3A]`} onClick={() => submit()}>OK</button>
        </div>
        <Link href="/" className="text-[#C9BBA6] underline">Back to ordering</Link>
      </div>
    </main>
  );
}
