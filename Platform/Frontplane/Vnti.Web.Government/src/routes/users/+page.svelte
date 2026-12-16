<script lang="ts">
	import Card from '@vnti/ui/card.svelte';
	import CardHeader from '@vnti/ui/card-header.svelte';
	import CardTitle from '@vnti/ui/card-title.svelte';
	import CardDescription from '@vnti/ui/card-description.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import Input from '@vnti/ui/input.svelte';
	import Label from '@vnti/ui/label.svelte';
	import Select from '@vnti/ui/select.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, f: fmt, status } = $derived(i18n(page.data.locale));
	const when = (value: string | null | undefined) => fmt.dateTime(value);
	const roleName = (code: string) => {
		const stored = data.roles.find((r) => r.code === code);
		const builtIn = t(`staff.role.${code}`);
		return builtIn !== `staff.role.${code}` ? builtIn : ((page.data.locale === 'ar' ? stored?.nameAr : null) ?? stored?.name ?? code);
	};
	const roles = $derived(data.assignable.map((code) => [code, roleName(code)] as const));
</script>

<div class="grid gap-4">
	<div>
		<h1 class="text-2xl font-semibold">{t('nav.staff')}</h1>
		<p class="text-sm text-muted-foreground">{t('staff.description')}</p>
	</div>
	{#if form?.error}<Alert variant="destructive">{form.error}</Alert>{/if}
	{#if form?.done}<Alert>{form.done}</Alert>{/if}

	<Card>
		<CardHeader>
			<CardTitle>{t('staff.invite')}</CardTitle>
			<CardDescription>{t('staff.invite.description')}</CardDescription>
		</CardHeader>
		<CardContent>
			<form method="POST" action="?/invite" class="flex flex-wrap items-end gap-3">
				<Label>{t('common.email')}<Input name="email" type="email" required class="w-64" /></Label>
				<Label>{t('case.name')}<Input name="displayName" required maxlength={100} class="w-48" /></Label>
				<Label>{t('staff.role')}<Select name="role" class="w-48">{#each roles as [value, text] (value)}<option {value}>{text}</option>{/each}</Select></Label>
				<Button type="submit">{t('staff.send')}</Button>
			</form>
		</CardContent>
	</Card>

	<Card>
		<CardContent class="pt-5">
			<table class="w-full text-sm">
				<thead class="text-start text-muted-foreground">
					<tr><th class="py-1">{t('staff.account')}</th><th>{t('staff.role')}</th><th>{t('mov.state')}</th><th>{t('common.change')}</th></tr>
				</thead>
				<tbody>
					{#each data.users as u (u.id)}
						<tr class="border-t align-top">
							<td class="py-2">{#if data.canEditAccess}<a class="font-medium text-primary hover:underline" href={`/users/${u.id}`}>{u.displayName}</a>{:else}{u.displayName}{/if}<div class="text-xs text-muted-foreground">{t('staff.since', { email: u.email, when: when(u.createdAt) })}</div></td>
							<td>{roleName(u.role)}</td>
							<td class="flex flex-wrap gap-1 py-2">
								<Badge variant={u.active ? 'secondary' : 'outline'}>{u.active ? t('staff.active') : t('staff.deactivated')}</Badge>
								{#if u.invitationPending}<Badge variant="outline">{t('staff.pending')}</Badge>{/if}
								{#if u.locked}<Badge variant="destructive">{t('staff.locked')}</Badge>{/if}
							</td>
							<td>
								{#if u.id === data.self}
									<span class="text-xs text-muted-foreground">{t('staff.self')}</span>
								{:else}
									<div class="grid gap-2">
										<form method="POST" action="?/role" class="flex flex-wrap gap-2">
											<input type="hidden" name="id" value={u.id} /><input type="hidden" name="email" value={u.email} />
											<Select name="role" class="w-44" value={u.role}>{#each roles as [value, text] (value)}<option {value}>{text}</option>{/each}</Select>
											<Input name="reason" required placeholder={t('common.reason')} class="w-40" />
											<Button type="submit" size="sm" variant="outline">{t('staff.changeRole')}</Button>
										</form>
										<form method="POST" action="?/active" class="flex flex-wrap gap-2">
											<input type="hidden" name="id" value={u.id} /><input type="hidden" name="email" value={u.email} />
											<input type="hidden" name="active" value={String(!u.active)} />
											<Input name="reason" required placeholder={t('common.reason')} class="w-40" />
											<Button type="submit" size="sm" variant={u.active ? 'destructive' : 'outline'}>{u.active ? t('staff.deactivate') : t('staff.reactivate')}</Button>
										</form>
										<div class="flex gap-2">
											{#if u.locked}
												<form method="POST" action="?/unlock"><input type="hidden" name="id" value={u.id} /><input type="hidden" name="email" value={u.email} /><Button type="submit" size="sm" variant="outline">{t('staff.unlock')}</Button></form>
											{/if}
											{#if u.invitationPending}
												<form method="POST" action="?/reinvite"><input type="hidden" name="id" value={u.id} /><input type="hidden" name="email" value={u.email} /><Button type="submit" size="sm" variant="outline">{t('staff.newCode')}</Button></form>
											{/if}
										</div>
									</div>
								{/if}
							</td>
						</tr>
					{/each}
				</tbody>
			</table>
		</CardContent>
	</Card>
</div>
