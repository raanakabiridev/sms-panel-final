<script setup>
import { watch } from "vue";
import { useRoute, useRouter } from "vue-router";
import { session } from "./services/api";
import Shell from "./components/Shell.vue";
const router = useRouter();
const route = useRoute();
watch(
  () => session.user,
  (user) => {
    if (!user && !route.meta.public)
      router.replace({ name: "login", query: { next: route.name } });
  },
);
</script>
<template>
  <RouterView v-if="$route.meta.public" />
  <Shell v-else-if="session.user"><RouterView :key="$route.name" /></Shell>
</template>
