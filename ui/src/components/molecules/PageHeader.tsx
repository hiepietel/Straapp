import type { ReactNode } from "react";

export interface PageHeaderProps {
  title: string;
  description?: ReactNode;
  /** Buttons that act on the whole page. */
  actions?: ReactNode;
}

export default function PageHeader({ title, description, actions }: PageHeaderProps) {
  return (
    <header className={`pt-8 max-sm:pt-4 ${actions ? "flex flex-wrap items-end justify-between gap-4 max-sm:gap-3" : ""}`}>
      <div>
        <h1 className="text-3xl font-extrabold tracking-tight max-sm:text-2xl">{title}</h1>
        {description && <p className="mt-1 text-mute max-sm:text-sm">{description}</p>}
      </div>
      {actions && <div className="flex gap-2">{actions}</div>}
    </header>
  );
}
