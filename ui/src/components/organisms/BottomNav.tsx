import type { MouseEvent } from "react";
import { Menu } from "lucide-react";
import type { Route } from "../../hooks/useRoute";
import { NAV_LINKS } from "../../utils/navigation";

export interface BottomNavProps {
  route: Route;
  menuOpen: boolean;
  /** The id of the menu the last button opens. */
  menuId: string;
  onMenuToggle: (e: MouseEvent<HTMLElement>) => void;
}

const LINKS = NAV_LINKS.filter((link) => link.primary);
const ITEM = "flex h-14 w-full flex-col items-center justify-center gap-0.5 text-xs font-semibold";

// Phones only: the most used pages and the menu, within reach of a thumb.
export default function BottomNav({ route, menuOpen, menuId, onMenuToggle }: BottomNavProps) {
  const elsewhere = !LINKS.some((link) => link.matches.includes(route.name));

  return (
    <nav
      aria-label="Most used pages"
      className="fixed inset-x-0 bottom-0 z-[1100] border-t border-line bg-chalk pr-[env(safe-area-inset-right)] pb-[env(safe-area-inset-bottom)] pl-[env(safe-area-inset-left)] sm:hidden"
    >
      <ul className="grid grid-cols-5">
        {LINKS.map(({ href, label, icon: Icon, matches }) => {
          const current = matches.includes(route.name);
          return (
            <li key={href}>
              <a href={href} aria-current={current ? "page" : undefined} className={`${ITEM} ${current ? "text-ink" : "text-mute"}`}>
                <span className={`rounded-full px-3 py-0.5 ${current ? "bg-ink text-chalk" : ""}`}>
                  <Icon className="size-5" aria-hidden="true" />
                </span>
                {label}
              </a>
            </li>
          );
        })}
        <li>
          <button
            type="button"
            aria-expanded={menuOpen}
            aria-controls={menuId}
            onClick={onMenuToggle}
            className={`${ITEM} ${elsewhere ? "text-ink" : "text-mute"}`}
          >
            {/* The open page is one of those in the menu. */}
            <span className={`rounded-full px-3 py-0.5 ${elsewhere ? "bg-ink text-chalk" : ""}`}>
              <Menu className="size-5" aria-hidden="true" />
            </span>
            Menu
          </button>
        </li>
      </ul>
    </nav>
  );
}
