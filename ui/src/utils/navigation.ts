import { BarChart3, Bike, CalendarDays, Cpu, Flame, ListChecks, PieChart, RefreshCw, UserRound } from "lucide-react";
import type { LucideIcon } from "lucide-react";
import {
  CALENDAR_HREF,
  DEVICES_HREF,
  GEAR_HREF,
  HEATMAP_HREF,
  INSIGHTS_HREF,
  LIST_HREF,
  PROFILE_HREF,
  STATISTICS_HREF,
  SYNC_HREF,
} from "../hooks/useRoute";
import type { Route } from "../hooks/useRoute";

export interface NavLink {
  href: string;
  label: string;
  icon: LucideIcon;
  /** Which routes count as "here" for this link. */
  matches: readonly Route["name"][];
  /** One of the most used pages: also in the bar at the bottom of a phone's screen. */
  primary?: boolean;
}

export const NAV_LINKS: readonly NavLink[] = [
  { href: LIST_HREF, label: "Activities", icon: ListChecks, matches: ["list", "activity"], primary: true },
  { href: STATISTICS_HREF, label: "Statistics", icon: BarChart3, matches: ["statistics"], primary: true },
  { href: CALENDAR_HREF, label: "Calendar", icon: CalendarDays, matches: ["calendar"], primary: true },
  { href: INSIGHTS_HREF, label: "General statistics", icon: PieChart, matches: ["insights"] },
  { href: HEATMAP_HREF, label: "Heatmap", icon: Flame, matches: ["heatmap"], primary: true },
  { href: GEAR_HREF, label: "Gear", icon: Bike, matches: ["gear"] },
  { href: DEVICES_HREF, label: "Devices", icon: Cpu, matches: ["devices"] },
  { href: PROFILE_HREF, label: "Profile", icon: UserRound, matches: ["profile"] },
  { href: SYNC_HREF, label: "Sync", icon: RefreshCw, matches: ["sync"] },
];
