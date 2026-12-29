<!--
	ADR-089 (Ahmad 29 December 2026): whether the passport has a chip, asked with two pictures of a cover instead of a list,
	so that the traveller can compare them with the passport in their hand. The cover is of no country. "I'm not sure" goes
	the way of the chip. The app shows the same (Pages/ChipChoice.cs).
-->
<script lang="ts">
	import { Check } from '@lucide/svelte';
	import type { i18n } from '#lib/i18n.js';

	let { value = $bindable(''), t }: { value?: string; t: ReturnType<typeof i18n>['t'] } = $props();
	const card = 'relative flex cursor-pointer items-center justify-center rounded-xl border-2 bg-card p-3 text-center text-sm transition-colors has-[:focus-visible]:ring-[3px] has-[:focus-visible]:ring-ring/50';
</script>

{#snippet symbol(classes: string)}
	<svg viewBox="0 0 36 22" class={classes} fill="none" stroke="currentColor" stroke-width="2.4" stroke-linejoin="round" aria-hidden="true">
		<path d="M2 2h32v18H2zM2 11h10.500M23.500 11H34" /><circle cx="18" cy="11" r="5.500" />
	</svg>
{/snippet}

{#snippet tick(on: boolean)}
	{#if on}<span class="absolute end-2 top-2 flex size-5 items-center justify-center rounded-full bg-primary text-primary-foreground"><Check class="size-3.5" /></span>{/if}
{/snippet}

<fieldset class="grid min-w-0 gap-3">
	<legend class="mb-2 text-sm font-medium">{t('profile.passport.chipQuestion')}</legend>
	<div class="flex items-center gap-3">
		{@render symbol('h-9 w-auto shrink-0')}
		<p class="text-sm text-muted-foreground">{t('profile.passport.chipHelp')}</p>
	</div>
	<div class="grid max-w-md grid-cols-2 gap-3">
		{#each [{ code: 'yes', text: t('profile.passport.chipYes') }, { code: 'no', text: t('profile.passport.chipNone') }] as option (option.code)}
			<label class={[card, value === option.code ? 'border-primary bg-primary/5' : 'hover:border-primary/40']}>
				<input type="radio" name="chip" value={option.code} required class="sr-only" bind:group={value} />
				<span class="grid justify-items-center gap-2">
					<span class="flex h-32 w-23 flex-col items-center justify-center gap-3 rounded-s-sm rounded-e-lg bg-[#0b2a5b] text-[#fbbf24]" aria-hidden="true">
						<span class="text-[9px] font-bold tracking-widest" dir="ltr">PASSPORT</span>
						<span class="size-8 rounded-full border-2 border-current"></span>
						{@render symbol(option.code === 'yes' ? 'h-4 w-auto' : 'invisible h-4 w-auto')}
					</span>
					<span class="font-semibold">{option.text}</span>
				</span>
				{@render tick(value === option.code)}
			</label>
		{/each}
	</div>
	<label class={[card, 'max-w-md', value === 'unsure' ? 'border-primary bg-primary/5' : 'hover:border-primary/40']}>
		<input type="radio" name="chip" value="unsure" required class="sr-only" bind:group={value} />{t('profile.passport.chipUnsure')}
		{@render tick(value === 'unsure')}
	</label>
</fieldset>
