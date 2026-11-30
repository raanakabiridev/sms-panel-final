<script setup>
import { onMounted, reactive, ref } from "vue";
import { Save, X } from "lucide-vue-next";
import { api, list, session } from "../services/api";
import { modules } from "../services/navigation";
import DepartmentField from "./DepartmentField.vue";
import AudiencePreview from "./AudiencePreview.vue";
import ProviderEditor from "./ProviderEditor.vue";
const props = defineProps({
  module: String,
  row: Object,
  defaultDepartment: Number,
});
const emit = defineEmits(["close", "saved"]);
const data = reactive({
  title: props.row?.title || "",
  active: props.row?.active ?? true,
  departmentId:
    props.row?.departmentId ??
    props.defaultDepartment ??
    session.user.departmentId,
  details: { nature: "Transactional", role: "Operator", ...props.row?.details },
});
const columns = ref([]),
  parameters = ref({}),
  settings = ref({}),
  types = ref([]),
  audiences = ref([]),
  activeAudience = ref(null),
  error = ref(""),
  busy = ref(false);
async function metadata() {
  if (props.module !== "templates") return;
  const departmentId = data.departmentId;
  try {
    const [typesPage, audiencePage] = await Promise.all([
      list("message-types", { departmentId, limit: 100 }),
      list("audiences", { departmentId, limit: 100 }),
    ]);
    if (data.departmentId !== departmentId) return;
    types.value = typesPage.items.filter((x) => x.active);
    audiences.value = audiencePage.items.filter((x) => x.active);
  } catch (e) {
    error.value = e.message;
  }
}
onMounted(metadata);
function capture(next) {
  columns.value = next;
  if (next.length) {
    if (!next.includes(data.details.phoneColumn))
      data.details.phoneColumn =
        next.find((x) => /phone|mobile/i.test(x)) ?? next[0];
    if (!next.includes(data.details.keyColumn))
      data.details.keyColumn = next.find((x) => /^id$/i.test(x)) ?? next[0];
  }
}
async function save() {
  busy.value = true;
  error.value = "";
  try {
    let details = { ...data.details };
    if (props.module === "audiences") {
      if (!columns.value.length)
        throw new Error("ابتدا پیش‌نمایش کوئری را اجرا کنید.");
      details.parameters = parameters.value;
    }
    if (props.module === "provider-api") {
      if (!settings.value.sendMessage?.url)
        throw new Error("نشانی عملیات ارسال پیامک را وارد کنید.");
      try {
        details = Object.fromEntries(
          Object.entries(settings.value)
            .filter(([, op]) => op.url)
            .map(([key, op]) => [
              key,
              {
                ...op,
                params: JSON.parse(op.params),
                headers: JSON.parse(op.headers),
              },
            ]),
        );
      } catch {
        throw new Error("ساختار JSON پارامترها یا هدرها معتبر نیست.");
      }
    }
    await api(
      "/modules/" + props.module + (props.row ? "/" + props.row.id : ""),
      { method: props.row ? "PUT" : "POST", body: { ...data, details } },
    );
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
      <h2>
        {{
          module === "provider-api"
            ? "پیکربندی API"
            : row
              ? "ویرایش مورد"
              : "افزودن مورد"
        }}
        <small>{{ modules[module].title }}</small>
      </h2>
      <button class="icon" aria-label="بستن فرم" @click="$emit('close')">
        <X :size="20" />
      </button>
    </div>
    <form class="editor-body" @submit.prevent="save">
      <div class="form-grid">
        <label
          >عنوان<input
            v-model.trim="data.title"
            required
            maxlength="160"
            :readonly="module === 'provider-api'"
        /></label>
        <DepartmentField
          v-if="module !== 'departments'"
          v-model="data.departmentId"
          :disabled="!!row"
          @update:model-value="metadata"
        />
      </div>
      <template v-if="module === 'audiences'">
        <label
          >کوئری SQL<textarea
            v-model="data.details.sql"
            dir="ltr"
            rows="6"
            maxlength="12000"
            required
            placeholder="SELECT Id, Mobile FROM dbo.vw_Customers WHERE Credit >= @MinCredit"
          ></textarea>
        </label>
        <AudiencePreview
          v-model="parameters"
          :sql="data.details.sql"
          :department-id="data.departmentId"
          :phone-column="data.details.phoneColumn"
          @preview="capture"
        />
        <div v-if="columns.length" class="form-grid">
          <label
            >ستون شماره تلفن<select v-model="data.details.phoneColumn">
              <option v-for="c in columns" :key="c">{{ c }}</option>
            </select></label
          >
          <label
            >ستون کلید یکتا<select v-model="data.details.keyColumn">
              <option v-for="c in columns" :key="c">{{ c }}</option>
            </select></label
          >
        </div>
      </template>
      <template v-if="module === 'templates'">
        <div class="form-grid">
          <label
            >نوع پیامک<select
              v-model.number="data.details.messageTypeId"
              required
            >
              <option :value="undefined" disabled>انتخاب کنید</option>
              <option v-for="item in types" :key="item.id" :value="item.id">
                {{ item.title }}
              </option>
            </select></label
          >
          <label
            >مخاطب برای مشاهده متغیرها<select v-model="activeAudience">
              <option :value="null">انتخاب کنید</option>
              <option v-for="item in audiences" :key="item.id" :value="item">
                {{ item.title }}
              </option>
            </select></label
          >
        </div>
        <div v-if="activeAudience" class="chips">
          <button
            v-for="c in JSON.parse(activeAudience.details.columns)"
            :key="c"
            class="secondary"
            type="button"
            dir="ltr"
            @click="
              data.details.text = (data.details.text || '') + '{' + c + '}'
            "
          >
            {{ "{" + c + "}" }}
          </button>
        </div>
        <label
          >متن قالب<textarea
            v-model="data.details.text"
            required
            maxlength="1600"
            rows="5"
            placeholder="{CustomerName} عزیز، به چرم مشهد خوش آمدید."
          ></textarea>
        </label>
      </template>
      <label v-if="module === 'message-types'"
        >ماهیت پیامک<select v-model="data.details.nature">
          <option value="Transactional">عملیاتی</option>
          <option value="Promotional">تبلیغاتی</option>
        </select></label
      >
      <div v-if="module === 'users'" class="form-grid">
        <label
          >موبایل<input
            v-model="data.details.phone"
            dir="ltr"
            inputmode="tel"
            pattern="09[0-9]{9}"
            required
        /></label>
        <label
          >نقش<select v-model="data.details.role">
            <option value="Admin">مدیر سامانه</option>
            <option value="Operator">کارشناس ارسال</option>
            <option value="Viewer">مشاهده‌گر</option>
          </select></label
        >
      </div>
      <ProviderEditor v-if="module === 'provider-api'" v-model="settings" />
      <label v-if="module !== 'departments'" class="check"
        ><input v-model="data.active" type="checkbox" /> فعال</label
      >
      <p v-if="error" class="error" role="alert">{{ error }}</p>
      <div class="actions">
        <button class="primary" :disabled="busy">
          <Save :size="17" /> {{ busy ? "در حال ذخیره…" : "ذخیره" }}</button
        ><button class="secondary" type="button" @click="$emit('close')">
          انصراف
        </button>
      </div>
    </form>
  </section>
</template>
