# Readability and blank lines (GPT models)

GPT-based agents must use blank lines to make logical sections easy to scan:

- Separate imports from declarations, setup/state from derived values, and individual
  functions, computed blocks, watchers, lifecycle hooks, and test cases.
- Inside functions, separate preparation, validation/early exits, processing, and the final
  result. Keep short groups of related statements together; do not add a blank line after
  every statement.
- In Vue templates, separate distinct sibling UI sections; keep tightly related labels,
  values, and small controls grouped. Leave a blank line between top-level `<template>`,
  `<script>`, and `<style>` blocks.
- Preserve this spacing when editing existing code.
