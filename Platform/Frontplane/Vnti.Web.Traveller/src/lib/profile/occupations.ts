/**
 * ADR-063 (walkthrough item 15): the employer role is one of the ten major groups of the ILO International Standard
 * Classification of Occupations (ISCO-08). The code is what is stored and sent; the label is translated.
 */
export const occupationGroups = ['1', '2', '3', '4', '5', '6', '7', '8', '9', '0'] as const;
export type OccupationGroup = (typeof occupationGroups)[number];

/** A stored role that is not a group code (older profiles kept free text) is shown as it is. */
export const isOccupationGroup = (value: string | null | undefined): value is OccupationGroup => occupationGroups.includes(value as OccupationGroup);
