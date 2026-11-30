<script setup>
const logo = import.meta.env.VITE_BRAND_LOGO_URL;
</script>
<template>
  <img v-if="logo" class="brand-logo" :src="logo" alt="چرم مشهد" />
  <div v-else class="brand">
    <span class="brand-mark" aria-hidden="true"><i></i><i></i></span>
    <span><strong>چرم مشهد</strong><small>MASHHAD LEATHER</small></span>
  </div>
</template>
