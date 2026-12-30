<script lang="ts">
	import Alert from '@vnti/ui/alert.svelte';
	import { buttonClass } from '@vnti/ui/button.svelte';
	import { countryName } from '@vnti/ui/i18n';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data }: PageProps = $props();
	const { t } = $derived(i18n(data.locale));
	const country = $derived(countryName(data.locale));
	const hosts = $derived(data.members.filter((m) => m.hostsOthers));
	// ADR-096: "Change country" on the sign-in page leads to the sign-in page of the country chosen here.
	const keep = $derived(data.signIn ? '?for=login' : '');
	// ADR-063: a citizen of a country that is not a member chooses that nationality on the sign-up page.
	const link = (portal: string | null) => (portal === null ? null : data.signIn ? `${portal}/login` : `${portal}/register?nationality=other`);
</script>

<p class="mt-1.5 mb-4 text-sm text-pretty text-muted-foreground">{t('start.lead')}</p>

{#if data.citizen === 'OTHER'}
	<p class="mb-3 text-sm font-medium">{t('start.hostTitle')}</p>
	<p class="mb-4 text-sm text-pretty text-muted-foreground">{t('start.hostLead')}</p>
	<p class="mb-4 text-sm text-pretty text-muted-foreground">{t('start.residentHint')}</p>
	{#if hosts.length === 0}
		<Alert>{t('start.noHosts')}</Alert>
	{:else}
		<ul class="grid gap-2">
			{#each hosts as m (m.country)}
				<li>
					{#if link(m.portal)}
						<a class="{buttonClass('outline')} w-full !justify-between" href={link(m.portal)}><span>{country(m.country)}</span><span class="text-xs text-muted-foreground">{t(data.signIn ? 'login.title' : 'start.signUpThere')}</span></a>
					{:else}
						<span class="{buttonClass('outline')} pointer-events-none w-full !justify-between opacity-60">{country(m.country)}<span class="text-xs">{t('start.noPortal')}</span></span>
					{/if}
				</li>
			{/each}
		</ul>
	{/if}
	<p class="mt-5 text-sm"><a class="underline underline-offset-4" href="/start{keep}">{t('start.back')}</a></p>
{:else}
	<p class="mb-3 text-sm font-medium">{t('start.passport')}</p>
	<ul class="grid gap-2">
		{#each data.members as m (m.country)}
			<li><a class="{buttonClass('outline')} w-full !justify-between" href="/start?citizen={m.country}{keep && '&for=login'}"><span>{country(m.country)}</span><span class="font-mono text-xs text-muted-foreground">{m.nationality}</span></a></li>
		{/each}
		<li><a class="{buttonClass('outline')} w-full !justify-between" href="/start?citizen=other{keep && '&for=login'}"><span>{t('start.other')}</span><span class="text-xs text-muted-foreground">{t('start.otherHint')}</span></a></li>
	</ul>
	{#if data.citizen}<Alert class="mt-4">{t('start.noPortal')}</Alert>{/if}
{/if}
