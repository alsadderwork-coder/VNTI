<script lang="ts">
	import { enhance } from '@vnti/ui/enhance';
	import { MapPin, Truck } from '@lucide/svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import Card from '@vnti/ui/card.svelte';
	import CardHeader from '@vnti/ui/card-header.svelte';
	import CardTitle from '@vnti/ui/card-title.svelte';
	import CardDescription from '@vnti/ui/card-description.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import ContactFields from '#lib/profile/ContactFields.svelte';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t } = $derived(i18n(data.locale));
	const contact = $derived(data.contact);
</script>

<div class="grid gap-4">
	<PageHeader title={t('card.order.title')} subtitle={t('card.order.lead')} icon={Truck} />
	<form method="POST" use:enhance class="mx-auto w-full max-w-3xl">
		<Card>
			<CardHeader icon={MapPin}>
				<CardTitle>{t('card.order.address')}</CardTitle>
				<CardDescription>{t('card.order.addressLead')}</CardDescription>
			</CardHeader>
			<CardContent class="grid gap-4 sm:grid-cols-2">
				{#if form?.error}<Alert variant="destructive" formError class="sm:col-span-2">{form.error}</Alert>{/if}
				{#if data.again}<Alert class="sm:col-span-2">{t('card.order.again')}</Alert>{/if}
				<ContactFields {contact} required locale={data.locale} nationality={data.nationality} homeNationality={data.homeNationality} />
				<div class="flex flex-wrap justify-end gap-2 sm:col-span-2">
					<Button variant="outline" href="/card">{t('ui.cancel')}</Button>
					<Button type="submit">{t('card.order.submit')}</Button>
				</div>
			</CardContent>
		</Card>
	</form>
</div>
