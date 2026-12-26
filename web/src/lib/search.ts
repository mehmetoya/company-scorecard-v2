/** What a search box sends: a tab or a line end from pasted text counts as a space (the API refuses it, B-32). */
export const searchText = (typed: string) => typed.replace(/ *\p{Cc}[\p{Cc} ]*/gu, ' ').trim()
