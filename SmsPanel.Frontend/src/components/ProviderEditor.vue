<script setup>
import { computed, ref } from "vue";
const settings = defineModel({ required: true });
const operations = [
  ["sendMessage", "ارسال پیامک"],
  ["getDeliveryStatus", "وضعیت تحویل"],
  ["getBalance", "موجودی"],
];
const tabs = ["Params", "Headers", "Auth", "Body", "Response"];
const operation = ref("sendMessage"),
  tab = ref("Params");
const current = computed(
  () =>
    (settings.value[operation.value] ??= {
      method: "POST",
      url: "",
      params: "{}",
      headers: "{}",
      body: "",
      authType: "None",
      authValue: "",
      successPath: "",
      referencePath: "",
    }),
);
</script>
<template>
  <div class="subpanel">
    <div class="form-grid">
      <label
        >عملیات<select v-model="operation">
          <option v-for="[key, title] in operations" :key="key" :value="key">
            {{ title }}
          </option>
        </select></label
      >
    </div>
    <div class="form-grid provider-url">
      <label
        >متد<select v-model="current.method">
          <option>POST</option>
          <option>GET</option>
          <option>PUT</option>
        </select></label
      >
      <label
        >نشانی سرویس<input
          v-model="current.url"
          dir="ltr"
          type="url"
          placeholder="https://api.sms.ir/..."
          :required="operation === 'sendMessage'"
      /></label>
    </div>
    <div class="tabs" dir="ltr">
      <button
        v-for="item in tabs"
        :key="item"
        type="button"
        :class="{ active: item === tab }"
        @click="tab = item"
      >
        {{ item }}
      </button>
    </div>
    <label v-if="tab === 'Params'"
      >پارامترها به صورت JSON<textarea
        v-model="current.params"
        dir="ltr"
        rows="4"
      ></textarea>
    </label>
    <label v-else-if="tab === 'Headers'"
      >هدرها به صورت JSON<textarea
        v-model="current.headers"
        dir="ltr"
        rows="4"
      ></textarea>
    </label>
    <div v-else-if="tab === 'Auth'" class="form-grid">
      <label
        >نوع احراز هویت<select v-model="current.authType">
          <option>None</option>
          <option>Basic</option>
          <option>Bearer</option>
          <option>API Key</option>
        </select></label
      >
      <label v-if="current.authType !== 'None'"
        >مقدار محرمانه<input
          v-model="current.authValue"
          type="password"
          dir="ltr"
          autocomplete="new-password"
      /></label>
    </div>
    <label v-else-if="tab === 'Body'"
      >بدنه JSON<textarea
        v-model="current.body"
        dir="ltr"
        rows="5"
        placeholder='{"mobile":"{{PhoneNumber}}","message":"{{MessageText}}"}'
      ></textarea>
    </label>
    <div v-else class="form-grid">
      <label
        >مسیر موفقیت<input
          v-model="current.successPath"
          dir="ltr"
          placeholder="$.success" /></label
      ><label
        >مسیر شناسه پیامک<input
          v-model="current.referencePath"
          dir="ltr"
          placeholder="$.messageId"
      /></label>
    </div>
    <p class="muted">
      متغیرهای پیام <code v-pre>{{ PhoneNumber }}</code> و
      <code v-pre>{{ MessageText }}</code>
    </p>
  </div>
</template>
