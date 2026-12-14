<script lang="ts">
	import Button from '@vnti/ui/button.svelte';
</script>

<section class="grid gap-6 py-10">
	<h1 class="text-3xl font-semibold tracking-tight">One verified profile. Several destinations.</h1>
	<p class="max-w-2xl text-muted-foreground">
		Verify your identity once, then apply to several participating destinations in one submission. Each destination receives only what you consent to share, and decides on its own.
	</p>
	<div class="flex gap-2">
		<Button href="/register" size="lg">Create account</Button>
		<Button href="/login" variant="outline" size="lg">Sign in</Button>
	</div>
</section>
