import {
  LayoutGrid,
  Layers,
  Route,
  Tags,
  Building2,
  UsersRound,
  FileText,
  CalendarClock,
  Plug,
  SlidersHorizontal,
  ChartNoAxesCombined,
  MessagesSquare,
  CircleAlert,
  ShieldCheck,
  ListChecks,
  Send,
} from "lucide-vue-next";

export const groups = [
  { title: "نمای کلی", links: [["dashboard", "پیشخوان", LayoutGrid]] },
  {
    title: "عملیات پیامکی",
    links: [
      ["plans", "برنامه‌های ارسال", CalendarClock],
      ["direct", "ارسال تکی", Send],
      ["audiences", "مخاطبین", UsersRound],
      ["templates", "قالب‌ها", FileText],
    ],
  },
  {
    title: "اطلاعات پایه",
    links: [
      ["message-types", "انواع پیامک", Layers],
      ["sending-methods", "شیوه‌های ارسال", Route],
      ["tags", "تگ‌ها", Tags],
      ["departments", "دپارتمان‌ها", Building2],
    ],
  },
  {
    title: "تنظیمات",
    links: [
      ["providers", "پروایدرها", Plug],
      ["provider-api", "تنظیمات API", SlidersHorizontal],
    ],
  },
  {
    title: "گزارش‌ها",
    links: [
      ["plan-reports", "گزارش برنامه‌ها", ChartNoAxesCombined],
      ["messages", "سوابق پیامک", MessagesSquare],
      ["failed", "ارسال ناموفق", CircleAlert],
      ["activities", "فعالیت‌ها", ListChecks],
    ],
  },
  { title: "مدیریت", links: [["users", "کاربران و دسترسی‌ها", ShieldCheck]] },
];
export const modules = Object.fromEntries(
  groups.flatMap((group) =>
    group.links.map(([key, title, icon]) => [
      key,
      { title, icon, group: group.title },
    ]),
  ),
);
export const fa = (n) => new Intl.NumberFormat("fa-IR").format(n);
export const date = (value) =>
  value
    ? new Intl.DateTimeFormat("fa-IR", {
        dateStyle: "medium",
        timeStyle: "short",
        timeZone: "Asia/Tehran",
      }).format(new Date(value))
    : "—";
export const labels = {
  SQL: "کوئری SQL",
  Excel: "اکسل",
  Once: "یک‌بار",
  Weekly: "هفتگی",
  Poll: "بررسی رکورد جدید",
  Transactional: "عملیاتی",
  Promotional: "تبلیغاتی",
  Admin: "مدیر",
  Operator: "کارشناس",
  Viewer: "مشاهده‌گر",
  Accepted: "پذیرفته‌شده",
  Queued: "در صف",
  Sending: "در حال ارسال",
  Unknown: "نتیجه نامشخص",
  Failed: "ناموفق",
  Deferred: "در انتظار",
  Scheduled: "زمان‌بندی‌شده",
  Preparing: "در حال آماده‌سازی",
  Prepared: "آماده‌شده",
  Success: "موفق",
};
