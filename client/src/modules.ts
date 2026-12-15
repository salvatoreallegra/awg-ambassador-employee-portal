import {
  CalendarDays,
  ShieldCheck,
  Wallet,
  ArrowLeftRight,
  Megaphone,
  Lightbulb,
  PackageSearch,
  Users,
  BookOpen,
  MapPin,
  LayoutDashboard,
  UserPlus,
} from "lucide-react";
export type Field = {
  key: string;
  label: string;
  type?: string;
  options?: string[];
  optional?: boolean;
  management?: boolean;
};
const f = (
  key: string,
  label: string,
  type?: string,
  optional?: boolean,
): Field => ({ key, label, type, optional });
const choice = (key: string, label: string, ...options: string[]): Field => ({
  key,
  label,
  options,
});
export const employee = f("employeeId", "Employee", "employee");
export const message = f("message", "Response", "textarea");
export const ticketStatus = choice(
  "status",
  "Status",
  "Open",
  "In progress",
  "Resolved",
);
type Module = {
  title: string;
  icon: typeof Users;
  section: string;
  description?: string;
  path?: string;
  action?: string;
  management?: boolean;
  fields?: Field[];
};
export const modules = {
  overview: { title: "Overview", icon: LayoutDashboard, section: "Workspace" },
  "time-off": {
    title: "Time off",
    icon: CalendarDays,
    section: "Employee services",
    description: "Request time away and track approval decisions.",
    path: "time-off",
    action: "Request time off",
    fields: [
      f("start", "First day", "date"),
      f("end", "Last day", "date"),
      f("reason", "Reason", "textarea", true),
    ],
  },
  incidents: {
    title: "Disciplinary notices",
    icon: ShieldCheck,
    section: "Employee services",
    description: "Review confidential notices and employee responses.",
    path: "incidents",
    action: "Create draft",
    management: true,
    fields: [
      employee,
      f("date", "Incident date", "date"),
      f("category", "Incident category"),
      choice(
        "warning",
        "Warning level",
        "Verbal warning",
        "Written warning",
        "Final warning",
      ),
      f("description", "Description", "textarea"),
      f("correctiveAction", "Corrective action", "textarea"),
    ],
  },
  payroll: {
    title: "Payroll inquiries",
    icon: Wallet,
    section: "Employee services",
    description: "Report a pay discrepancy and follow the conversation.",
    path: "tickets/payroll",
    action: "New inquiry",
    fields: [
      choice(
        "category",
        "Category",
        "Missing hours",
        "Incorrect pay",
        "Missing gratuities",
        "Other",
      ),
      f("description", "Describe the discrepancy", "textarea"),
    ],
  },
  shifts: {
    title: "Shift coverage",
    icon: ArrowLeftRight,
    section: "Operations",
    description: "Find available shifts and confirm coverage.",
    path: "shifts",
    action: "Post a shift",
    management: true,
    fields: [
      f("title", "Shift name"),
      f("date", "Shift date", "date"),
      f("hours", "Hours and time zone"),
      f("details", "Details", "textarea", true),
    ],
  },
  announcements: {
    title: "Announcements",
    icon: Megaphone,
    section: "Operations",
    description: "Company updates and notices that require acknowledgment.",
    path: "announcements",
    action: "Create announcement",
    management: true,
    fields: [
      f("title", "Title"),
      f("body", "Announcement", "textarea"),
      f("requiresAcknowledgment", "Require acknowledgment", "checkbox"),
    ],
  },
  suggestions: {
    title: "Suggestions",
    icon: Lightbulb,
    section: "Operations",
    description: "Share ideas and raise operational concerns.",
    path: "tickets/suggestions",
    action: "Submit suggestion",
    fields: [
      choice("category", "Category", "Suggestion", "Operational concern"),
      f("description", "Describe your suggestion or concern", "textarea"),
    ],
  },
  "lost-property": {
    title: "Lost & found",
    icon: PackageSearch,
    section: "Operations",
    description: "Log found property and track its return.",
    path: "lost-property",
    action: "Log found property",
    fields: [
      f("date", "Date found", "date"),
      f("vehicle", "Vehicle reference"),
      f("description", "Item description", "textarea"),
      f("storage", "Storage location"),
      {
        ...f(
          "passengerDetails",
          "Confidential passenger details",
          "textarea",
          true,
        ),
        management: true,
      },
    ],
  },
  events: {
    title: "Las Vegas events",
    icon: MapPin,
    section: "Operations",
    description:
      "Upcoming conventions, concerts and major events in Las Vegas.",
    path: "events",
    action: "Add event",
    management: true,
    fields: [
      f("title", "Event name"),
      f("venue", "Venue"),
      f("start", "Start date", "date"),
      f("end", "End date", "date"),
      f("attendance", "Estimated attendance", "number", true),
      f("demonstration", "Label as demonstration data", "checkbox"),
    ],
  },
  directory: {
    title: "Employee directory",
    icon: Users,
    section: "Company",
    description: "Find an employee or department contact.",
    path: "directory",
  },
  resources: {
    title: "Resources & policies",
    icon: BookOpen,
    section: "Company",
    description: "Department contacts, policies, FAQs and employee resources.",
    path: "resources",
    action: "Add resource",
    management: true,
    fields: [
      choice(
        "category",
        "Category",
        "Department contact",
        "Policy",
        "FAQ",
        "Resource",
      ),
      f("title", "Title"),
      f("body", "Resource content", "textarea"),
    ],
  },
  accounts: {
    title: "Accounts",
    icon: UserPlus,
    section: "Company",
    description: "Create accounts, change roles, and manage sign-in access.",
    path: "accounts",
    action: "Create account",
    management: true,
    fields: [
      f("displayName", "Display name"),
      f("department", "Department"),
      f("email", "Work email", "email"),
      f("password", "Initial password", "password"),
      choice("role", "Role", "Employee", "Manager", "Administrator"),
    ],
  },
} satisfies Record<string, Module>;
export type Page = keyof typeof modules;
export const moduleFor = (page: Page): Module => modules[page];
