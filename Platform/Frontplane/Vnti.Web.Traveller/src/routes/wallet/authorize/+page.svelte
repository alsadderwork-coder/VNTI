<script lang="ts">
	import Card from '@vnti/ui/card.svelte';
	import CardHeader from '@vnti/ui/card-header.svelte';
	import CardTitle from '@vnti/ui/card-title.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, f } = $derived(i18n(data.locale));
</script>

<Card class="mx-auto max-w-lg">
	<CardHeader><CardTitle>{t('wallet.authorize.title')}</CardTitle></CardHeader>
	<CardContent class="grid gap-4">
		{#if !data.valid}
			<Alert variant="destructive">{t('wallet.authorize.invalid')}</Alert>
		{:else if form && 'cancelled' in form}
			<Alert>{t('wallet.authorize.cancelled')}</Alert>
		{:else}
			<p class="text-sm">{t('wallet.authorize.body', { destination: data.node })}</p>
			{#if form && 'error' in form && form.error}<Alert variant="destructive" formError>{form.error}</Alert>{/if}
			<form method="POST" action="?/approve" class="grid gap-4">
				{#if data.granted.length > 0}
					<fieldset class="grid gap-2">
						<legend class="text-sm font-medium">{t('wallet.authorize.choose')}</legend>
						{#each data.granted as d, i (d.id)}
							<label class="flex items-center gap-2 text-sm">
								<input type="radio" name="draftId" value={d.id} checked={i === 0} />
								{d.productCode} · {d.applicationNumber ?? ''}{d.validUntil ? ` · ${f.endDate(d.validUntil)}` : ''}
							</label>
						{/each}
					</fieldset>
					<Button type="submit">{t('wallet.authorize.approve')}</Button>
				{:else}
					<Alert>{t('wallet.authorize.none', { destination: data.node })}</Alert>
				{/if}
			</form>
			<form method="POST" action="?/cancel"><Button type="submit" variant="outline" class="w-full">{t('wallet.authorize.cancel')}</Button></form>
		{/if}
	</CardContent>
</Card>
