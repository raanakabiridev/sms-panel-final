<script setup>
import { computed, reactive, ref, watch } from "vue";
import { ArrowLeft, ArrowRight, Check, UploadCloud, X } from "lucide-vue-next";
import { api, list, session } from "../services/api";
import { fa, labels } from "../services/navigation";
import AudiencePreview from "./AudiencePreview.vue";
import DepartmentField from "./DepartmentField.vue";

const props = defineProps({ defaultDepartment: Number });
const emit = defineEmits(["close", "saved"]);
const form = reactive({
  title: "",
  departmentId: props.defaultDepartment ?? session.user.departmentId,
  active: true,
  source: "SQL",
  messageTypeId: null,
  audienceId: null,
  templateId: null,
  parameters: {},
  providerIds: [],
  tags: [],
  schedule: "Once",
  startAt: "",
  endAt: "",
  intervalSeconds: 60,
  days: [],
  from: "09:00",
  until: "20:00",
  recipientLimit: 1,
});
const step = ref(0),
  metadata = ref({}),
  file = ref(null),
  maps = ref([]),
  columns = ref([]),
  busy = ref(false),
  loading = ref(false),
  error = ref("");
const steps = computed(() => [
  "اطلاعات عمومی",
  form.source === "SQL" ? "مخاطبین" : "فایل اکسل",
  ...(form.source === "SQL" ? ["قالب"] : []),
  "پروایدر",
  "زمان‌بندی",
  "تأیید",
]);
const current = computed(() => steps.value[step.value]);
const audience = computed(() =>
  metadata.value.audiences?.find((x) => x.id === form.audienceId),
);
const type = computed(() =>
  metadata.value["message-types"]?.find((x) => x.id === form.messageTypeId),
);
const promo = computed(() => type.value?.details.nature === "Promotional");
const compatible = computed(
  () =>
    metadata.value.templates?.filter(
      (row) =>
        row.details.messageTypeId === form.messageTypeId &&
        [...row.details.text.matchAll(/\{([A-Za-z_]\w*)\}/g)].every(([, key]) =>
          columns.value.some((x) => x.toLowerCase() === key.toLowerCase()),
        ),
    ) ?? [],
);
const weekdays = [
  [6, "شنبه"],
  [0, "یکشنبه"],
  [1, "دوشنبه"],
  [2, "سه‌شنبه"],
  [3, "چهارشنبه"],
  [4, "پنجشنبه"],
  [5, "جمعه"],
];
watch(
  () => form.departmentId,
  async (departmentId) => {
    loading.value = true;
    error.value = "";
    Object.assign(form, {
      messageTypeId: null,
      audienceId: null,
      templateId: null,
      providerIds: [],
      tags: [],
      parameters: {},
    });
    file.value = null;
    maps.value = [];
    columns.value = [];
    try {
      const names = [
        "message-types",
        "audiences",
        "templates",
        "providers",
        "tags",
      ];
      const results = await Promise.all(
        names.map((key) => list(key, { departmentId, limit: 100 })),
      );
      if (form.departmentId === departmentId)
        metadata.value = Object.fromEntries(
          names.map((key, i) => [
            key,
            results[i].items.filter(
              (x) => x.active && (key !== "providers" || x.details.configured),
            ),
          ]),
        );
    } catch (e) {
      if (form.departmentId === departmentId) error.value = e.message;
    } finally {
      if (form.departmentId === departmentId) loading.value = false;
    }
  },
  { immediate: true },
);
watch(
  () => form.audienceId,
  () => {
    form.parameters = {};
    form.templateId = null;
    columns.value = [];
  },
);
watch(
  () => form.source,
  () => {
    if (form.source === "Excel" && form.schedule === "Poll")
      form.schedule = "Once";
  },
);
watch(
  () => form.messageTypeId,
  () => {
    form.templateId = null;
  },
);
function toggleProvider(id, checked) {
  form.providerIds = checked
    ? [...form.providerIds, id]
    : form.providerIds.filter((x) => x !== id);
}
async function upload(event) {
  const input = event.target.files?.[0];
  if (!input) return;
  busy.value = true;
  error.value = "";
  file.value = null;
  maps.value = [];
  try {
    const body = new FormData();
    body.set("file", input);
    body.set("departmentId", form.departmentId);
    file.value = await api("/spreadsheets", { method: "POST", body });
    maps.value = file.value.sheets.map((sheet) => ({
      sheet: sheet.name,
      selected: false,
      phoneColumn: sheet.columns[0],
      textColumn: sheet.columns[1],
    }));
  } catch (e) {
    error.value = e.message;
  } finally {
    busy.value = false;
  }
}
function validate() {
  if (step.value === 0 && (!form.title.trim() || !form.messageTypeId))
    return "عنوان و نوع پیامک را انتخاب کنید.";
  if (
    current.value === "مخاطبین" &&
    (!form.audienceId || !columns.value.length)
  )
    return "ابتدا مخاطب را انتخاب و پیش‌نمایش را اجرا کنید.";
  if (current.value === "فایل اکسل") {
    const selected = maps.value.filter((x) => x.selected);
    if (
      !selected.length ||
      selected.some(
        (x) =>
          !x.phoneColumn || !x.textColumn || x.phoneColumn === x.textColumn,
      )
    )
      return "شیت و دو ستون متفاوت را انتخاب کنید.";
  }
  if (
    current.value === "قالب" &&
    !compatible.value.some((x) => x.id === form.templateId)
  )
    return "یک قالب سازگار انتخاب کنید.";
  if (current.value === "پروایدر" && !form.providerIds.length)
    return "حداقل یک پروایدر انتخاب کنید.";
  if (current.value === "زمان‌بندی") {
    if ((promo.value || form.schedule === "Once") && !form.startAt)
      return "تاریخ و ساعت شروع را وارد کنید.";
    if (
      (promo.value || form.schedule === "Weekly") &&
      (!form.days.length ||
        !form.from ||
        !form.until ||
        form.until <= form.from)
    )
      return "روزها و بازهٔ مجاز ارسال را کامل کنید.";
    if (promo.value && !form.endAt) return "تاریخ و ساعت پایان را وارد کنید.";
  }
  return "";
}
function iso(value) {
  return value ? new Date(value + "+03:30").toISOString() : null;
}
async function next() {
  error.value = validate();
  if (error.value) return;
  if (step.value < steps.value.length - 1) {
    step.value++;
    return;
  }
  busy.value = true;
  try {
    const { title, departmentId, active, ...details } = form;
    await api("/modules/plans", {
      method: "POST",
      body: {
        title,
        departmentId,
        active,
        details: {
          ...details,
          startAt: iso(details.startAt),
          endAt: iso(details.endAt),
          spreadsheetId: file.value?.id,
          sheets: maps.value
            .filter((x) => x.selected)
            .map(({ sheet, phoneColumn, textColumn }) => ({
              sheet,
              phoneColumn,
              textColumn,
            })),
          recipientLimit: promo.value ? details.recipientLimit : null,
          from: details.from || null,
          until: details.until || null,
        },
      },
    });
    emit("saved");
  } catch (e) {
    error.value = e.message;
  } finally {
    busy.value = false;
  }
}
</script>
<template>
  <section class="card editor">
    <div class="card-heading">
      <h2>برنامه ارسال جدید</h2>
      <button class="icon" aria-label="بستن فرم" @click="$emit('close')">
        <X :size="20" />
      </button>
    </div>
    <ol class="wizard-steps">
      <li
        v-for="(name, i) in steps"
        :key="name"
        :class="{ current: i === step, done: i < step }"
        :aria-current="i === step ? 'step' : undefined"
      >
        <span
          ><Check v-if="i < step" :size="15" /><template v-else>{{
            fa(i + 1)
          }}</template></span
        >{{ name }}
      </li>
    </ol>
    <form class="editor-body" @submit.prevent="next">
      <template v-if="step === 0">
        <div class="form-grid">
          <label
            >عنوان برنامه<input
              v-model.trim="form.title"
              required
              maxlength="160"
              placeholder="مثلاً اطلاع‌رسانی اعتبار مشتریان"
          /></label>
          <DepartmentField v-model="form.departmentId" />
          <label
            >نوع پیامک<select v-model="form.messageTypeId" required>
              <option :value="null" disabled>انتخاب کنید</option>
              <option
                v-for="x in metadata['message-types']"
                :key="x.id"
                :value="x.id"
              >
                {{ x.title }}
              </option>
            </select></label
          >
          <label
            >منبع مخاطبین<select v-model="form.source">
              <option value="SQL">کوئری SQL</option>
              <option value="Excel">فایل اکسل</option>
            </select></label
          >
        </div>
        <fieldset v-if="metadata.tags?.length">
          <legend>تگ‌ها</legend>
          <div class="chips">
            <label v-for="x in metadata.tags" :key="x.id" class="check"
              ><input v-model="form.tags" type="checkbox" :value="x.id" />{{
                x.title
              }}</label
            >
          </div>
        </fieldset>
      </template>
      <template v-else-if="current === 'مخاطبین'">
        <label
          >مخاطب<select v-model="form.audienceId" required>
            <option :value="null" disabled>انتخاب کنید</option>
            <option v-for="x in metadata.audiences" :key="x.id" :value="x.id">
              {{ x.title }}
            </option>
          </select></label
        >
        <AudiencePreview
          v-if="audience"
          :key="audience.id"
          v-model="form.parameters"
          :sql="audience.details.sql"
          :department-id="form.departmentId"
          :phone-column="audience.details.phoneColumn"
          @preview="columns = $event"
        />
      </template>
      <template v-else-if="current === 'فایل اکسل'">
        <label class="dropzone"
          ><UploadCloud :size="24" /> {{ file?.name || "بارگذاری فایل اکسل"
          }}<input type="file" accept=".xlsx" :disabled="busy" @change="upload"
        /></label>
        <div v-if="file" class="actions">
          <button
            class="secondary"
            type="button"
            @click="maps.forEach((x) => (x.selected = true))"
          >
            انتخاب همه شیت‌ها</button
          ><button
            class="secondary"
            type="button"
            @click="maps.forEach((x) => (x.selected = false))"
          >
            لغو انتخاب همه
          </button>
        </div>
        <div v-for="(map, i) in maps" :key="map.sheet" class="subpanel">
          <label class="check"
            ><input v-model="map.selected" type="checkbox" />{{
              map.sheet
            }}</label
          >
          <div v-if="map.selected" class="form-grid">
            <label
              >ستون موبایل<select v-model="map.phoneColumn" required>
                <option v-for="column in file.sheets[i].columns" :key="column">
                  {{ column }}
                </option>
              </select></label
            >
            <label
              >ستون متن پیامک<select v-model="map.textColumn" required>
                <option v-for="column in file.sheets[i].columns" :key="column">
                  {{ column }}
                </option>
              </select></label
            >
          </div>
        </div>
      </template>
      <template v-else-if="current === 'قالب'">
        <label
          >قالب سازگار<select v-model="form.templateId" required>
            <option :value="null" disabled>انتخاب کنید</option>
            <option v-for="x in compatible" :key="x.id" :value="x.id">
              {{ x.title }}
            </option>
          </select></label
        >
        <p v-if="!compatible.length" class="muted">
          قالب فعالی با این نوع پیامک و ستون‌های مخاطب وجود ندارد.
        </p>
        <p v-else-if="form.templateId" class="subpanel">
          {{ compatible.find((x) => x.id === form.templateId)?.details.text }}
        </p>
      </template>
      <template v-else-if="current === 'پروایدر'">
        <p class="muted">
          پروایدرها به ترتیب انتخاب استفاده می‌شوند. پروایدر بعدی پس از شکست
          قطعی امتحان می‌شود.
        </p>
        <label
          v-for="x in metadata.providers"
          :key="x.id"
          class="check subpanel"
        >
          <input
            type="checkbox"
            :checked="form.providerIds.includes(x.id)"
            @change="toggleProvider(x.id, $event.target.checked)"
          />{{ x.title }}
          <span v-if="form.providerIds.includes(x.id)" class="badge">{{
            fa(form.providerIds.indexOf(x.id) + 1)
          }}</span>
        </label>
        <p v-if="!metadata.providers?.length" class="muted">
          برای این دپارتمان پروایدر فعال و پیکربندی‌شده‌ای وجود ندارد.
        </p>
      </template>
      <template v-else-if="current === 'زمان‌بندی'">
        <div class="form-grid">
          <label
            >نوع زمان‌بندی<select v-model="form.schedule">
              <option value="Once">اجرای یک‌باره</option>
              <option value="Weekly">اجرای هفتگی</option>
              <option v-if="form.source === 'SQL'" value="Poll">
                بررسی رکوردهای جدید
              </option>
            </select></label
          >
          <label
            >تاریخ و ساعت شروع<input
              v-model="form.startAt"
              dir="ltr"
              type="datetime-local"
              :required="promo || form.schedule === 'Once'"
          /></label>
          <label
            >تاریخ و ساعت پایان<input
              v-model="form.endAt"
              dir="ltr"
              type="datetime-local"
              :required="promo"
          /></label>
          <label v-if="form.schedule === 'Poll'"
            >فاصله بررسی (ثانیه)<input
              v-model.number="form.intervalSeconds"
              type="number"
              min="30"
              max="86400"
              required
          /></label>
        </div>
        <fieldset v-if="promo || form.schedule === 'Weekly'">
          <legend>روزهای مجاز</legend>
          <div class="chips">
            <label v-for="[key, title] in weekdays" :key="key" class="check"
              ><input v-model="form.days" type="checkbox" :value="key" />{{
                title
              }}</label
            >
          </div>
          <div class="form-grid">
            <label
              >از ساعت<input v-model="form.from" type="time" required /></label
            ><label
              >تا ساعت<input v-model="form.until" type="time" required
            /></label>
            <label v-if="promo"
              >سقف ارسال به هر شماره<input
                v-model.number="form.recipientLimit"
                type="number"
                min="1"
                max="100"
                required
            /></label>
          </div>
        </fieldset>
        <p class="muted">زمان‌های فرم براساس ساعت تهران ثبت می‌شوند.</p>
        <label class="check"
          ><input v-model="form.active" type="checkbox" /> فعال</label
        >
      </template>
      <dl v-else class="review">
        <div>
          <dt>عنوان</dt>
          <dd>{{ form.title }}</dd>
        </div>
        <div>
          <dt>نوع پیامک</dt>
          <dd>{{ type?.title }}</dd>
        </div>
        <div>
          <dt>منبع</dt>
          <dd>{{ form.source === "SQL" ? audience?.title : file?.name }}</dd>
        </div>
        <div>
          <dt>قالب</dt>
          <dd>
            {{
              form.source === "SQL"
                ? compatible.find((x) => x.id === form.templateId)?.title
                : "متن فایل اکسل"
            }}
          </dd>
        </div>
        <div>
          <dt>پروایدرها</dt>
          <dd>
            {{
              form.providerIds
                .map(
                  (id) => metadata.providers?.find((x) => x.id === id)?.title,
                )
                .join("، ")
            }}
          </dd>
        </div>
        <div>
          <dt>زمان‌بندی</dt>
          <dd>{{ labels[form.schedule] }}</dd>
        </div>
      </dl>
      <p v-if="error" class="error" role="alert">{{ error }}</p>
      <div class="actions">
        <button class="primary" :disabled="busy || loading">
          {{ current === "تأیید" ? "ثبت برنامه" : "مرحله بعد" }}
          <component :is="current === 'تأیید' ? Check : ArrowLeft" :size="17" />
        </button>
        <button
          class="secondary"
          type="button"
          :disabled="busy"
          @click="step ? (step--, (error = '')) : $emit('close')"
        >
          <ArrowRight :size="17" />{{ step ? "مرحله قبل" : "انصراف" }}
        </button>
      </div>
    </form>
  </section>
</template>
