<!-- A password field with a button that shows what was typed (LIST 4). It hides again when the form is sent. -->
<script lang="ts">
	import type { HTMLInputAttributes } from 'svelte/elements';
	import { Eye, EyeOff } from '@lucide/svelte';
	import Input from './input.svelte';
	import { cn } from './utils.js';

	let { t, class: className, value = $bindable(), ...rest }: Omit<HTMLInputAttributes, 'type'> & { t: (key: string) => string } = $props();
	let shown = $state(false);
	let field: HTMLElement;

	$effect(() => {
		const form = field.closest('form');
		const hide = () => (shown = false);
		form?.addEventListener('submit', hide);
		return () => form?.removeEventListener('submit', hide);
	});
</script>

<span bind:this={field} data-field class="grid gap-1.5">
	<span class="relative block">
		<Input {...rest} bind:value type={shown ? 'text' : 'password'} autocapitalize="none" spellcheck="false" class={cn('pe-11', className)} />
		<button
			type="button"
			class="absolute inset-y-0 end-0 flex w-11 items-center justify-center rounded-e-lg text-muted-foreground transition-colors hover:text-foreground focus-visible:ring-[3px] focus-visible:ring-ring/50 focus-visible:outline-none"
			aria-label={t(shown ? 'ui.password.hide' : 'ui.password.show')}
			title={t(shown ? 'ui.password.hide' : 'ui.password.show')}
			onclick={() => (shown = !shown)}>
			{#if shown}<EyeOff class="size-4" />{:else}<Eye class="size-4" />{/if}
		</button>
	</span>
</span>
