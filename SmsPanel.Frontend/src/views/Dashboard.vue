<script setup>
import { onMounted, ref } from "vue";
import {
  ArrowLeft,
  CalendarClock,
  FileText,
  MessagesSquare,
  UsersRound,
} from "lucide-vue-next";
import { list, session } from "../services/api";
import { date, fa, labels } from "../services/navigation";
const cards = [
  ["plans", "برنامه‌های ارسال", CalendarClock],
  ["audiences", "مخاطبین", UsersRound],
  ["templates", "قالب‌ها", FileText],
  ["messages", "سوابق پیامک", MessagesSquare],
];
const pages = ref({});
const error = ref("");
onMounted(async () => {
  const results = await Promise.allSettled(
    cards.map(async ([key]) => [key, await list(key, { limit: 10 })]),
  );
  pages.value = Object.fromEntries(
    results.filter((x) => x.status === "fulfilled").map((x) => x.value),
  );
  if (results.some((x) => x.status === "rejected"))
    error.value = "برخی اطلاعات پیشخوان بارگیری نشد.";
});
</script>
<template>
  <section class="hero">
    <div>
      <span class="hero-label"><CalendarClock :size="16" /> عملیات پیامکی</span>
      <h1>پیشخوان پیامک</h1>
      <p>
        خوش آمدید، {{ session.user.name }}. برنامه‌های ارسال و وضعیت پیامک‌ها را
        از اینجا دنبال کنید.
      </p>
    </div>
    <RouterLink
      v-if="session.user.role !== 'Viewer'"
      class="hero-btn"
      :to="{ name: 'plans', query: { new: '1' } }"
      >برنامه ارسال جدید <ArrowLeft :size="18"
    /></RouterLink>
  </section>
  <p v-if="error" class="error" role="alert">{{ error }}</p>
  <div class="summary-grid">
    <RouterLink
      v-for="[key, title, icon] in cards"
      :key="key"
      :to="{ name: key }"
      class="summary card"
    >
      <span class="feature-icon"><component :is="icon" :size="21" /></span>
      <span
        ><b>{{ title }}</b
        ><small v-if="pages[key]"
          >{{ fa(pages[key].items.length)
          }}{{ pages[key].next ? "+" : "" }} مورد</small
        ></span
      >
      <ArrowLeft class="summary-arrow" :size="17" />
    </RouterLink>
  </div>
  <section class="card">
    <div class="card-heading">
      <div>
        <h2>آخرین برنامه‌های ارسال</h2>
        <p class="muted">وضعیت و زمان اجرای بعدی برنامه‌ها</p>
      </div>
      <RouterLink class="secondary" to="/plans"
        >همه برنامه‌ها <ArrowLeft :size="16"
      /></RouterLink>
    </div>
    <div v-if="pages.plans?.items.length" class="table-wrap">
      <table>
        <thead>
          <tr>
            <th>عنوان</th>
            <th>منبع</th>
            <th>وضعیت</th>
            <th>اجرای بعدی</th>
          </tr>
        </thead>
        <tbody>
          <tr v-for="row in pages.plans.items" :key="row.id">
            <td>{{ row.title }}</td>
            <td>{{ labels[row.details.source] }}</td>
            <td>
              <span class="badge">{{ labels[row.details.status] }}</span>
            </td>
            <td>{{ date(row.details.nextAt) }}</td>
          </tr>
        </tbody>
      </table>
    </div>
    <div v-else class="empty">
      <CalendarClock :size="29" />
      <p>
        {{
          pages.plans
            ? "هنوز برنامه‌ای ثبت نشده است."
            : "در حال بارگیری برنامه‌ها…"
        }}
      </p>
    </div>
  </section>
</template>
