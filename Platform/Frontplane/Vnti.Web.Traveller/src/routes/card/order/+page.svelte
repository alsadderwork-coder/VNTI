<script lang="ts">
	import { enhance } from '@vnti/ui/enhance';
	import { MapPin, Truck } from '@lucide/svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import Card from '@vnti/ui/card.svelte';
	import CardHeader from '@vnti/ui/card-header.svelte';
	import CardTitle from '@vnti/ui/card-title.svelte';
	import CardDescription from '@vnti/ui/card-description.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import Input from '@vnti/ui/input.svelte';
	import Label from '@vnti/ui/label.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import CountrySelect from '@vnti/ui/country-select.svelte';
	import { alpha2Of, worldCountryOptions } from '@vnti/ui/countries';
	import PhoneField from '#lib/profile/PhoneField.svelte';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t } = $derived(i18n(data.locale));
	const contact = $derived(data.contact);
	const world = $derived(worldCountryOptions(data.locale));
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
				<Label class="sm:col-span-2">{t('profile.contact.line1')}<Input name="addressLine1" required maxlength={120} autocomplete="address-line1" value={contact?.addressLine1 ?? ''} /></Label>
				<Label class="sm:col-span-2">{t('profile.contact.line2')}<Input name="addressLine2" maxlength={120} autocomplete="address-line2" value={contact?.addressLine2 ?? ''} /></Label>
				<Label>{t('profile.contact.city')}<Input name="city" required maxlength={80} autocomplete="address-level2" value={contact?.city ?? ''} /></Label>
				<Label>{t('profile.contact.region')}<Input name="region" maxlength={80} autocomplete="address-level1" value={contact?.region ?? ''} /></Label>
				<Label>{t('profile.contact.postalCode')}<Input name="postalCode" maxlength={20} dir="ltr" autocomplete="postal-code" value={contact?.postalCode ?? ''} /></Label>
				<Label>{t('profile.contact.country')}<CountrySelect name="country" required value={contact?.country ?? ''} options={world} scopeLabel={t('country.scope.world')} placeholder={t('country.search')} noResults={t('country.none')} /></Label>
				<div class="sm:col-span-2">
					<PhoneField name="phone" required value={contact?.phone ?? ''} defaultCountry={alpha2Of(contact?.country ?? data.nationality) ?? alpha2Of(data.homeNationality)} locale={data.locale} codeLabel={t('phone.code')} numberLabel={t('phone.number')} invalidText={(country) => t('phone.invalid', { country })} />
				</div>
				<div class="flex flex-wrap justify-end gap-2 sm:col-span-2">
					<Button variant="outline" href="/card">{t('ui.cancel')}</Button>
					<Button type="submit">{t('card.order.submit')}</Button>
				</div>
			</CardContent>
		</Card>
	</form>
</div>
