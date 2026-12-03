"use client";
import Link from "next/link";
import { Check } from "lucide-react";
import { BackButton, NeedsSession } from "@/components/Header";
import { ALLERGENS } from "@/lib/menu";
import { useStore, where } from "@/lib/store";

export default function Allergies() {
  return <NeedsSession><AllergyPicker /></NeedsSession>;
}

function AllergyPicker() {
  const { s, d } = useStore();
  const toggle = (a: string) =>
    d({
      t: "allergies",
      a: s.allergies.includes(a)
        ? s.allergies.filter((x) => x !== a)
        : [...s.allergies, a],
    });
  return (
    <main className="mx-auto flex min-h-screen max-w-4xl flex-col items-center justify-center gap-6 p-6 text-center">
      <div className="flex w-full items-center justify-between">
        <BackButton href="/" />
        <span className="rounded-full bg-ink px-5 py-2 font-bold text-cream">{where(s)}</span>
      </div>
      <h1 className="font-display text-4xl font-bold">Any food allergies?</h1>
      <p className="text-lg text-mute">
        Tap all that apply. We will warn you on dishes and tell the kitchen.
      </p>
      <div className="grid w-full grid-cols-2 gap-3 sm:grid-cols-5">
        {ALLERGENS.map((a) => {
          const on = s.allergies.includes(a);
          return (
            <button
              key={a}
              aria-pressed={on}
              onClick={() => toggle(a)}
              className={`relative h-[68px] w-full cursor-pointer rounded-2xl border-2 text-lg font-medium ${
                on
                  ? "border-honeyedge bg-honey text-honeyink"
                  : "border-[#CDBFAE] bg-white"
              }`}
            >
              {on && (
                <Check
                  aria-hidden="true"
                  className="absolute left-4 top-1/2 h-5 w-5 -translate-y-1/2"
                  strokeWidth={3}
                />
              )}
              {a}
            </button>
          );
        })}
      </div>
      <p className="font-bold">
        {s.allergies.length
          ? `Selected: ${s.allergies.join(", ")}`
          : "No allergies selected"}
      </p>
      <label className="flex w-full flex-col gap-2 text-left">
        <span className="font-bold">Other allergies or dietary needs <span className="font-normal text-mute">(optional)</span></span>
        <textarea
          value={s.note}
          onChange={(e) => d({ t: "note", v: e.target.value })}
          maxLength={200}
          rows={2}
          placeholder="For example: allergic to mushrooms, no pork, very mild please"
          className="w-full resize-none rounded-2xl border-2 border-[#CDBFAE] bg-white p-4 text-lg"
        />
        <span className="text-sm text-mute">The kitchen sees this note and must confirm it before cooking.</span>
      </label>
      <div className="flex flex-wrap justify-center gap-4">
        {s.allergies.length === 0 && !s.note.trim() ? (
          <Link href="/menu" className="btn h-16 px-8 text-lg">
            I have no allergies
          </Link>
        ) : (
          <Link href="/menu" className="btn btn-primary h-16">
            Continue to menu
          </Link>
        )}
      </div>
      <p className="text-mute">You can change this anytime from the menu.</p>
    </main>
  );
}
