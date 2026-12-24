/**
 * ADR-077 (Ahmad 24 December 2026): the look of each member country follows its flag until the country chooses its own
 * colours in Country settings. The stripes are the main fields of the flag as drawn in the open-source flag-icons set
 * (7.9), in reading order; they are screen colours, not the colour standards of a government. `primary` marks buttons,
 * links and the focus ring, `accent` the second colour, `sidebar` the active menu item. Red is never the primary colour,
 * because red means "refuse" and "error" in both portals.
 */
export type FlagColours = { stripes: string[]; primary: string; accent: string; sidebar: string };

export const flagColours: Record<string, FlagColours> = {
	// Caribbean
	BB: { stripes: ['#00267f', '#ffc726', '#00267f'], primary: '#00267f', accent: '#ffc726', sidebar: '#00267f' },
	BS: { stripes: ['#00778b', '#ffc72c', '#000000'], primary: '#00778b', accent: '#ffc72c', sidebar: '#00778b' },
	BZ: { stripes: ['#d90f19', '#171696', '#d90f19'], primary: '#171696', accent: '#d90f19', sidebar: '#171696' },
	GY: { stripes: ['#2a936a', '#ffffff', '#ffc20e', '#000000', '#be1e2d'], primary: '#1f7a56', accent: '#ffc20e', sidebar: '#1f7a56' },
	HT: { stripes: ['#00209f', '#d21034'], primary: '#00209f', accent: '#d21034', sidebar: '#00209f' },
	JM: { stripes: ['#007749', '#ffb81c', '#000000'], primary: '#007749', accent: '#ffb81c', sidebar: '#007749' },
	SR: { stripes: ['#377e3f', '#ffffff', '#b40a2d', '#ecc81d'], primary: '#377e3f', accent: '#ecc81d', sidebar: '#377e3f' },
	TT: { stripes: ['#da1a35', '#ffffff', '#000000', '#ffffff', '#da1a35'], primary: '#1a1a1a', accent: '#da1a35', sidebar: '#1a1a1a' },
	// Middle East
	JO: { stripes: ['#000000', '#ffffff', '#007a3d', '#ce1126'], primary: '#007a3d', accent: '#ce1126', sidebar: '#007a3d' },
	// Africa
	AO: { stripes: ['#cc092f', '#000000', '#ffcb00'], primary: '#1a1a1a', accent: '#ffcb00', sidebar: '#1a1a1a' },
	CI: { stripes: ['#ff8200', '#ffffff', '#009a44'], primary: '#00803a', accent: '#ff8200', sidebar: '#00803a' },
	GH: { stripes: ['#ce1126', '#fcd116', '#006b3f'], primary: '#006b3f', accent: '#fcd116', sidebar: '#006b3f' },
	KE: { stripes: ['#000000', '#bb0000', '#006600'], primary: '#006600', accent: '#bb0000', sidebar: '#006600' },
	NG: { stripes: ['#008753', '#ffffff', '#008753'], primary: '#00764a', accent: '#008753', sidebar: '#00764a' },
	RW: { stripes: ['#00a1de', '#fad201', '#20603d'], primary: '#20603d', accent: '#00a1de', sidebar: '#20603d' },
	SN: { stripes: ['#00853f', '#fdef42', '#e31b23'], primary: '#007a3a', accent: '#fdef42', sidebar: '#007a3a' },
	UG: { stripes: ['#000000', '#ffe700', '#de3108'], primary: '#1a1a1a', accent: '#ffe700', sidebar: '#1a1a1a' },
	ZA: { stripes: ['#e1392d', '#ffffff', '#007847', '#ffb915', '#000c8a'], primary: '#007847', accent: '#ffb915', sidebar: '#000c8a' },
	ZM: { stripes: ['#198a00', '#de2010', '#000000', '#ef7d00'], primary: '#147000', accent: '#ef7d00', sidebar: '#147000' }
};

/** The VNTI colours, for a country without an entry above. */
export const vntiColours: FlagColours = { stripes: ['#1d4ed8', '#0ea5e9', '#fbbf24'], primary: '#2563eb', accent: '#0ea5e9', sidebar: '#033069' };

export const flagOf = (country: string | null | undefined): FlagColours => flagColours[(country ?? '').toUpperCase()] ?? vntiColours;
