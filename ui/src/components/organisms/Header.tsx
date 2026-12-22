import { useEffect, useId, useRef, useState } from "react";
import type { MouseEvent } from "react";
import { ExternalLink, LogOut, Menu, X } from "lucide-react";
import Avatar from "../atoms/Avatar";
import BottomNav from "./BottomNav";
import { LIST_HREF, PROFILE_HREF } from "../../hooks/useRoute";
import type { Route } from "../../hooks/useRoute";
import type { CurrentUser } from "../../services/auth";
import { NAV_LINKS } from "../../utils/navigation";

export interface HeaderProps {
  athlete: CurrentUser | null;
  route: Route;
  /** Shown only when there is a session to end (not in demo mode). */
  onLogout?: (() => void) | undefined;
}

/** The project's backlog (GitHub Issues), linked from the top bar. */
const BACKLOG_URL = "https://github.com/hiepietel/Straapp/issues";

// The app-wide top bar: a hamburger that opens the navigation drawer, the app name, a link to the
// backlog, and the athlete. Sticky and compact, so it stays on screen without costing much height.
// On a phone the hamburger moves to a bar at the bottom, next to the most used pages, and the drawer
// comes up from there.
export default function Header({ athlete, route, onLogout }: HeaderProps) {
  const [open, setOpen] = useState(false);
  const drawerId = useId();
  // The button that opened the drawer: the hamburger, or the one in the phone's bottom bar.
  const openerRef = useRef<HTMLElement | null>(null);
  const drawerRef = useRef<HTMLDivElement>(null);
  const name = [athlete?.firstname, athlete?.lastname].filter(Boolean).join(" ") || "Straapp";

  const toggleMenu = (e: MouseEvent<HTMLElement>) => {
    openerRef.current = e.currentTarget;
    setOpen((o) => !o);
  };

  // Any navigation (a link here, or back/forward) closes the drawer.
  useEffect(() => {
    setOpen(false);
  }, [route]);

  // While open: Esc closes it, focus moves into it, and returns to the button that opened it.
  useEffect(() => {
    if (!open) return;
    const opener = openerRef.current;
    drawerRef.current?.querySelector<HTMLElement>("a, button")?.focus();
    const onKey = (e: KeyboardEvent) => {
      if (e.key === "Escape") setOpen(false);
    };
    document.addEventListener("keydown", onKey);
    document.body.style.overflow = "hidden";
    return () => {
      document.removeEventListener("keydown", onKey);
      document.body.style.overflow = "";
      opener?.focus();
    };
  }, [open]);

  return (
    <>
      <header className="sticky top-0 z-[1100] border-b border-line bg-pavement/95 pt-[env(safe-area-inset-top)] backdrop-blur-sm">
        <div className="mx-auto flex max-w-6xl items-center justify-between gap-3 px-4 py-2.5 max-sm:py-1.5 sm:px-6">
          <div className="flex items-center gap-2">
            <button
              type="button"
              aria-expanded={open}
              aria-controls={drawerId}
              aria-label={open ? "Close menu" : "Open menu"}
              onClick={toggleMenu}
              className="tap flex items-center justify-center rounded-md p-2 hover:bg-chalk max-sm:hidden"
            >
              <Menu className="size-5" aria-hidden="true" />
            </button>
            <a href={LIST_HREF} className="tap flex items-center text-base font-extrabold tracking-tight">
              Straapp
            </a>
          </div>

          <div className="flex items-center gap-1">
            <a
              href={BACKLOG_URL}
              target="_blank"
              rel="noopener noreferrer"
              className="tap flex items-center justify-center gap-1.5 rounded-md px-2 py-2 text-sm font-semibold text-mute hover:bg-chalk hover:text-ink"
              aria-label="Backlog (GitHub Issues, opens in a new tab)"
            >
              <ExternalLink className="size-4" aria-hidden="true" />
              <span className="hidden sm:inline">Backlog</span>
            </a>
            <a
              href={PROFILE_HREF}
              className="tap flex items-center gap-2 rounded-full py-1 pr-3 pl-1 max-sm:pr-1 text-sm font-semibold hover:bg-chalk"
              aria-label={`View profile: ${name}`}
            >
              <Avatar src={athlete?.profileUrl} name={name} className="size-8 text-xs" />
              <span className="hidden sm:inline">{name}</span>
            </a>
          </div>
        </div>
      </header>

      <BottomNav route={route} menuOpen={open} menuId={drawerId} onMenuToggle={toggleMenu} />

      {/* The drawer: always rendered so it can slide, but inert and hidden from AT when closed. */}
      <div
        className={`fixed inset-0 z-[1200] bg-scrim/40 transition-opacity motion-reduce:transition-none ${
          open ? "opacity-100" : "pointer-events-none opacity-0"
        }`}
        onClick={() => setOpen(false)}
        aria-hidden="true"
      />
      <div
        ref={drawerRef}
        id={drawerId}
        role="dialog"
        aria-modal="true"
        aria-label="Menu"
        inert={!open}
        className={`fixed inset-y-0 left-0 z-[1300] flex w-72 max-w-[85vw] flex-col bg-chalk shadow-xl transition-transform motion-reduce:transition-none max-sm:top-auto max-sm:max-h-[85dvh] max-sm:w-full max-sm:max-w-none max-sm:rounded-t-xl max-sm:pb-[env(safe-area-inset-bottom)] ${
          open
            ? "translate-x-0"
            : // Below the screen, and hidden once there: some phones let you scroll a little past the end.
              "-translate-x-full max-sm:invisible max-sm:translate-x-0 max-sm:translate-y-full max-sm:not-motion-reduce:transition-[translate,visibility]"
        }`}
      >
        <div className="flex items-center justify-between border-b border-line px-4 py-3 max-sm:py-1.5">
          <p className="font-extrabold tracking-tight">Straapp</p>
          <button
            type="button"
            onClick={() => setOpen(false)}
            aria-label="Close menu"
            className="tap flex items-center justify-center rounded-md p-2 hover:bg-pavement"
          >
            <X className="size-5" aria-hidden="true" />
          </button>
        </div>

        <nav aria-label="Main" className="flex-1 overflow-y-auto p-2">
          <ul className="space-y-1">
            {NAV_LINKS.map(({ href, label, icon: Icon, matches }) => {
              const current = matches.includes(route.name);
              return (
                <li key={href}>
                  <a
                    href={href}
                    aria-current={current ? "page" : undefined}
                    // Same route (e.g. already on Statistics): no route change will close it.
                    onClick={() => setOpen(false)}
                    className={`tap flex items-center gap-3 rounded-md px-3 py-2.5 font-semibold ${
                      current ? "bg-ink text-chalk" : "hover:bg-pavement"
                    }`}
                  >
                    <Icon className="size-5" aria-hidden="true" />
                    {label}
                  </a>
                </li>
              );
            })}
          </ul>
        </nav>

        {onLogout && (
          <div className="border-t border-line p-2">
            <button
              type="button"
              onClick={onLogout}
              className="tap flex w-full items-center gap-3 rounded-md px-3 py-2.5 font-semibold text-mute hover:bg-pavement hover:text-ink"
            >
              <LogOut className="size-5" aria-hidden="true" />
              Log out
            </button>
          </div>
        )}
      </div>
    </>
  );
}
