<script setup lang="ts">
import SystemTabs from '@/components/navigation/SystemTabs.vue'
</script>

<template>
  <v-container fluid>
    <v-row dense>
      <v-col>
        <SystemTabs />
      </v-col>
    </v-row>

    <!-- Pages bring their own v-container, so drop its side padding to avoid doubling this one's -->
    <router-view class="px-0" />
  </v-container>
</template>
