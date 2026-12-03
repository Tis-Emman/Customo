import type { Metadata } from "next";
import { Fraunces, DM_Sans } from "next/font/google";
import "./globals.css";
import { Provider } from "@/lib/store";
import { LangProvider } from "@/lib/i18n";

const fr = Fraunces({ subsets: ["latin"], variable: "--font-fraunces" });
const dm = DM_Sans({ subsets: ["latin"], variable: "--font-dmsans" });
export const metadata: Metadata = { title: "Customo" };

export default function RootLayout({ children }: { children: React.ReactNode }) {
  return (
    <html lang="en" className={`${fr.variable} ${dm.variable}`}>
      <body className="font-sans"><LangProvider><Provider>{children}</Provider></LangProvider></body>
    </html>
  );
}
