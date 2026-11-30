<script setup>
import { computed, onMounted, ref, watch } from "vue";
import { useRoute, useRouter } from "vue-router";
import { ChevronLeft, Pencil, Plus, Search } from "lucide-vue-next";
import { list, session } from "../services/api";
import { date, fa, labels, modules } from "../services/navigation";
import DepartmentField from "../components/DepartmentField.vue";
import EntryEditor from "../components/EntryEditor.vue";
import PlanWizard from "../components/PlanWizard.vue";
const route = useRoute(),
  router = useRouter(),
  module = route.name,
  meta = modules[module];
const readonly = ["plan-reports", "messages", "failed", "activities"].includes(
  module,
);
const adminOnly = [
  "departments",
  "users",
  "providers",
  "provider-api",
].includes(module);
const canEdit = computed(
  () =>
    !readonly &&
    session.user.role !== "Viewer" &&
    (!adminOnly || session.user.role === "Admin"),
);
const department = ref(null),
  search = ref(""),
  page = ref(null),
  busy = ref(false),
  error = ref(""),
  editor = ref(null),
  notice = ref("");
const fields =
  {
    "message-types": [["nature", "ماهیت"]],
    users: [
      ["role", "نقش"],
      ["phone", "موبایل"],
    ],
    audiences: [
      ["phoneColumn", "ستون موبایل"],
      ["keyColumn", "کلید یکتا"],
    ],
    templates: [["text", "متن قالب"]],
    plans: [
      ["source", "منبع"],
      ["schedule", "زمان‌بندی"],
      ["status", "وضعیت"],
      ["nextAt", "اجرای بعدی"],
    ],
    "plan-reports": [
      ["source", "منبع"],
      ["schedule", "زمان‌بندی"],
      ["status", "وضعیت"],
      ["nextAt", "اجرای بعدی"],
    ],
    messages: [
      ["status", "وضعیت"],
      ["createdAt", "زمان ثبت"],
      ["providerReference", "شناسه سرویس"],
    ],
    failed: [
      ["status", "وضعیت"],
      ["createdAt", "زمان ثبت"],
      ["providerReference", "شناسه سرویس"],
    ],
    activities: [
      ["outcome", "نتیجه"],
      ["entityId", "شناسه رکورد"],
      ["userId", "شناسه کاربر"],
      ["createdAt", "زمان"],
      ["correlationId", "شناسه رهگیری"],
    ],
  }[module] ?? [];
const tags = ref([]),
  tagId = ref(null);
watch(
  department,
  async (departmentId) => {
    if (module !== "plan-reports") return;
    tagId.value = null;
    try {
      const page = await list("tags", { departmentId, limit: 100 });
      if (department.value === departmentId) tags.value = page.items;
    } catch (e) {
      error.value = e.message;
    }
  },
  { immediate: true },
);
const firstLabel =
  module === "activities"
    ? "عملیات"
    : ["messages", "failed"].includes(module)
      ? "شماره موبایل"
      : "عنوان";
const statusColumn =
  !readonly &&
  module !== "departments" &&
  !fields.some(([key]) => key === "status");
async function load(append = false) {
  if (busy.value) return;
  busy.value = true;
  error.value = "";
  try {
    const response = await list(module, {
      departmentId: department.value,
      search: search.value,
      tagId: tagId.value,
      before: append ? page.value?.next : null,
    });
    page.value = append
      ? { ...response, items: [...page.value.items, ...response.items] }
      : response;
  } catch (e) {
    error.value = e.message;
  } finally {
    busy.value = false;
  }
}
function start(row = null) {
  editor.value = { row };
  notice.value = "";
}
function close() {
  editor.value = null;
  if (route.query.new) router.replace({ name: module });
}
function saved() {
  close();
  notice.value = "اطلاعات با موفقیت ثبت شد.";
  load();
}
function cell(key, value) {
  if (key === "createdAt" || key === "nextAt") return date(value);
  return (
    labels[value] ?? (typeof value === "number" ? fa(value) : value || "—")
  );
}
onMounted(() => {
  load();
  if (module === "plans" && route.query.new && canEdit.value) start();
});
</script>
<template>
  <div class="page-heading">
    <div>
      <div class="eyebrow">
        <component :is="meta.icon" :size="17" />{{ meta.group }}
      </div>
      <h1>{{ meta.title }}</h1>
    </div>
    <button
      v-if="canEdit && module !== 'provider-api' && !editor"
      class="primary"
      @click="start()"
    >
      <Plus :size="19" />{{
        module === "plans" ? "برنامه ارسال جدید" : "افزودن مورد"
      }}
    </button>
  </div>
  <PlanWizard
    v-if="editor && module === 'plans'"
    :default-department="department"
    @close="close"
    @saved="saved"
  />
  <EntryEditor
    v-else-if="editor"
    :module="module"
    :row="editor.row"
    :default-department="department"
    @close="close"
    @saved="saved"
  />
  <div v-else>
    <p v-if="notice" class="success" role="status">{{ notice }}</p>
    <section class="card">
      <form class="filters" @submit.prevent="load()">
        <label
          >{{ firstLabel
          }}<span class="input-icon"
            ><Search :size="17" /><input
              v-model.trim="search"
              :placeholder="
                module === 'activities'
                  ? 'نام عملیات'
                  : firstLabel + ' را وارد کنید'
              " /></span
        ></label>
        <DepartmentField
          v-if="session.user.role === 'Admin' && module !== 'departments'"
          v-model="department"
          all
        />
        <label v-if="module === 'plan-reports'"
          >تگ<select v-model="tagId">
            <option :value="null">همه تگ‌ها</option>
            <option v-for="tag in tags" :key="tag.id" :value="tag.id">
              {{ tag.title }}
            </option>
          </select></label
        >
        <button class="secondary" :disabled="busy">اعمال فیلتر</button>
      </form>
      <p v-if="error" class="error inset" role="alert">{{ error }}</p>
      <div v-if="page?.items.length" class="table-wrap">
        <table>
          <thead>
            <tr>
              <th>{{ firstLabel }}</th>
              <th v-for="[key, title] in fields" :key="key">{{ title }}</th>
              <th v-if="statusColumn">وضعیت</th>
              <th v-if="canEdit && module !== 'plans'">عملیات</th>
            </tr>
          </thead>
          <tbody>
            <tr v-for="row in page.items" :key="row.id">
              <td
                class="row-title"
                :dir="
                  module === 'activities' || firstLabel === 'شماره موبایل'
                    ? 'ltr'
                    : undefined
                "
              >
                {{ row.title }}
              </td>
              <td v-for="[key] in fields" :key="key">
                <span
                  v-if="key === 'status' || key === 'outcome'"
                  class="badge"
                  :class="row.details[key]"
                  >{{ cell(key, row.details[key]) }}</span
                ><span v-else>{{ cell(key, row.details[key]) }}</span>
              </td>
              <td v-if="statusColumn">
                <span class="badge" :class="{ Success: row.active }">{{
                  row.active ? "فعال" : "غیرفعال"
                }}</span>
              </td>
              <td v-if="canEdit && module !== 'plans'">
                <button class="secondary small" @click="start(row)">
                  <Pencil :size="14" />{{
                    module === "provider-api" ? "پیکربندی" : "ویرایش"
                  }}
                </button>
              </td>
            </tr>
          </tbody>
        </table>
      </div>
      <div v-else class="empty">
        <component :is="meta.icon" :size="30" />
        <p>{{ busy ? "در حال بارگیری…" : "موردی برای نمایش وجود ندارد." }}</p>
      </div>
      <div v-if="page?.next" class="pagination">
        <button class="secondary" :disabled="busy" @click="load(true)">
          موارد بیشتر <ChevronLeft :size="16" />
        </button>
      </div>
    </section>
  </div>
</template>
