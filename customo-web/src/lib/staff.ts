"use client";
import { useSyncExternalStore } from "react";

// The staff sign-in for this device: a token from the PIN, kept until it expires (12 hours) or someone locks the screen.
const KEY = "customo-staff";
type Saved = { token: string; expiresAt: number };

const listeners = new Set<() => void>();
const emit = () => listeners.forEach((l) => l());

function read(): Saved | null {
  try {
    const raw = localStorage.getItem(KEY);
    if (!raw) return null;
    const s = JSON.parse(raw) as Saved;
    return s.expiresAt > Date.now() ? s : null;
  } catch { return null; }
}

export const staffToken = (): string | null => (typeof window === "undefined" ? null : read()?.token ?? null);

export function saveStaff(token: string, expiresAt: number) {
  try { localStorage.setItem(KEY, JSON.stringify({ token, expiresAt })); } catch { /* storage blocked */ }
  emit();
}

export function lockStaff() {
  try { localStorage.removeItem(KEY); } catch { /* storage blocked */ }
  emit();
}

function subscribe(l: () => void) {
  listeners.add(l);
  const onStorage = (e: StorageEvent) => { if (e.key === KEY) l(); };   // another tab signed in or out
  window.addEventListener("storage", onStorage);
  return () => { listeners.delete(l); window.removeEventListener("storage", onStorage); };
}

// The current token, or null when signed out. undefined while the page hasn't loaded in the browser yet.
export function useStaffToken(): string | null | undefined {
  return useSyncExternalStore(subscribe, staffToken, () => undefined);
}
