# Scenario walkthrough

Result for every scenario of `add-file-explorer-v1`, on Windows 11 Pro 10.0.26300, 2026-12-29.

- **Test:** the named automated test covers it.
- **App:** `spikes/Fex.EndToEnd` did it with the published app, using the named check.
- **By hand:** the user tried it with the published app and confirmed it.
- **Open:** only a person can judge it, or it needs the mouse or other hardware. Not done yet.

146 scenarios: 126 passed, 20 with an open part.

## explorer-appearance

| Scenario | Passed | Open |
|---|---|---|
| Side-by-side comparison | - | Compare with Windows Explorer |
| Nothing selected | Test: `Commands_that_need_a_selection_are_disabled_without_one` |  |
| Registered file type | Test: `Icons_have_the_requested_size_and_are_partly_transparent`, `Files_of_a_type_share_an_icon_unless_they_carry_their_own` | Compare the icons with Explorer |
| Theme changes while running | Test: `Open_windows_follow_the_theme` | Switch the Windows theme |
| High contrast | Test: `Open_windows_follow_the_theme` | Switch on a contrast theme |
| Move to another display | - | Needs displays with different scaling |
| Snap layouts | App: `window` | Hover over the maximize button |
| Screen reader in the file list | Test: `Screen_readers_see_names_and_selection`; App: `window` | Listen with Narrator |

## file-list

| Scenario | Passed | Open |
|---|---|---|
| Large folder | Test: `Every_layout_places_and_finds_100000_items`, `Draws_only_visible_items`; App: `speed` |  |
| Slow icons | Test: `Images_arrive_later_and_are_loaded_once` |  |
| Leave while loading | Test: `Items_of_an_abandoned_folder_never_appear` |  |
| Switch view | Test: `Changing_the_view_keeps_the_selection` |  |
| Image thumbnails | Test: `Thumbnail_shows_the_content_the_right_way_up`, `Only_pictures_have_thumbnails` |  |
| Return to a folder | Test: `Folder_view_is_remembered` |  |
| Resize a column | Test: `Columns_can_be_resized_fitted_and_moved` |  |
| Fit a column to its content | Test: `Columns_can_be_resized_fitted_and_moved` |  |
| Numbers in names | Test: `Names_are_ordered_like_in_explorer` |  |
| Reverse the order | Test: `Clicking_a_header_sorts_and_reverses_and_keeps_the_selection` |  |
| Filter by text | Test: `Filters_by_name_ignoring_case`, `Filter_box_and_status_bar` |  |
| Clear the filter | Test: `Filter_box_and_status_bar` |  |
| Select a range | Test: `Selecting_with_the_mouse`, `Selecting_with_the_keyboard` |  |
| Add to the selection | Test: `Selecting_with_the_mouse` |  |
| Type to select | Test: `Typing_selects_the_next_match` |  |
| File created elsewhere | Test: `Created_and_deleted_files` |  |
| Many changes at once | Test: `Too_many_changes_lead_to_the_right_result` |  |
| Location without change notifications | Test: `Refresh_shows_the_current_contents` |  |
| Show hidden items | Test: `Hidden_items_appear_in_all_tabs` |  |
| Protected system files | Test: `Protected_items_are_never_shown` |  |
| Select files | Test: `Filter_box_and_status_bar` |  |
| Open a file | Test: `Opening_files_and_folders` | Open a real file |
| No default program | - | Open a file of an unknown type |

## file-operations

| Scenario | Passed | Open |
|---|---|---|
| Name conflict | App: `dialogs` |  |
| Administrator rights needed | - | Copy a file to C:\Windows |
| App stays usable | App: `dialogs` |  |
| Copy to Explorer | App: `clipboard`; by hand |  |
| Cut in Explorer | App: `clipboard`; by hand |  |
| Cut items are marked | Test: `Cut_items_are_dimmed_until_they_are_pasted`, `Cut_marks_go_when_another_program_uses_the_clipboard` |  |
| Rename a file | Test: `Rename_selects_the_name_without_its_extension` |  |
| Invalid name | Test: `Invalid_name_is_explained` |  |
| New name is taken | Test: `Renaming_to_a_taken_name_offers_another`; App: `dialogs` |  |
| Rename several items | Test: `Renaming_several_numbers_them`, `Renaming_several_leaves_out_taken_names` |  |
| Change the extension | Test: `Changing_the_extension_asks_first` |  |
| Default name is taken | Test: `New_folder_is_numbered_and_can_be_named_at_once` |  |
| Normal delete | Test: `Delete_goes_to_the_recycle_bin_and_can_be_undone`; App: `dialogs` |  |
| Permanent delete | App: `closing` |  |
| No Recycle Bin | App: `dialogs` |  |
| Undo a delete | Test: `Delete_and_undo`; App: `dialogs` |  |
| Undo a copy | Test: `Copy_and_undo` |  |
| Undo is no longer possible | Test: `Changed_copy_is_not_removed`, `Undo_never_replaces_another_file`, `Moved_item_that_is_gone` |  |
| Same drive | Test: `Dropping_moves_on_the_same_drive_and_copies_to_another`; by hand |  |
| Different drive | Test: `Dropping_moves_on_the_same_drive_and_copies_to_another`; by hand |  |
| Force a copy | By hand |  |
| Drag to another program | By hand |  |
| Hover over a tab | Test: `Files_are_dropped_after_holding_them_over_a_tab`; by hand |  |
| Paste files | Test: `Copy_and_paste_selects_the_results` |  |

## file-preview

| Scenario | Passed | Open |
|---|---|---|
| Select a file | Test: `Text_follows_the_selection` |  |
| No single file selected | Test: `Text_follows_the_selection` |  |
| Hidden pane | Test: `Hidden_pane_creates_no_previews` |  |
| Move quickly through files | Test: `Moving_quickly_previews_only_the_last_file` |  |
| Late result | Test: `Late_result_is_discarded` |  |
| Damaged file | Test: `Damaged_images`, `Exception_of_a_plugin_becomes_a_message` |  |
| Plugin takes too long | Test: `Slow_plugin_that_can_be_cancelled_stays_available`, `Plugin_that_ignores_cancellation_is_removed` |  |
| Unsupported type | Test: `Text_follows_the_selection` |  |
| Delete a previewed file | Test: `Changed_file_is_shown_again_and_can_be_deleted` |  |
| Two plugins support a type | Test: `Highest_priority_is_used_until_it_declines` |  |
| Preferred plugin declines | Test: `Highest_priority_is_used_until_it_declines` |  |
| Consistent display | - | Compare a text file and a Markdown or JSON file |
| Contract crosses a process boundary | Test: `Every_format` |  |
| Plugin added | Test: `Added_plugin_is_used_for_the_next_file` |  |
| Plugin removed during a preview | Test: `Removing_the_busy_plugin_cancels_it_and_asks_the_next` |  |
| Text encoding | Test: `Text_encodings` |  |
| Very large text file | Test: `Long_text_is_shortened_between_characters`, `Longest_text_is_laid_out_quickly` |  |
| Binary content | Test: `Binary_data_is_not_text` |  |
| Rotated photo | Test: `Rotated_photos_are_upright` |  |
| Very large image | Test: `Large_images_are_scaled_down` |  |

## keyboard-shortcuts

| Scenario | Passed | Open |
|---|---|---|
| Rename | Test: `Shortcut_leads_to_its_command` |  |
| New folder | Test: `Shortcut_leads_to_its_command` |  |
| Properties | Test: `Shortcut_leads_to_its_command` |  |
| Go to the parent folder | Test: `Shortcut_leads_to_its_command` |  |
| Edit the address | Test: `Shortcut_leads_to_its_command` |  |
| New window | Test: `Shortcut_leads_to_its_command` |  |
| Go to the last tab | Test: `Shortcut_leads_to_its_command` |  |
| Switch to details | Test: `Shortcut_leads_to_its_command` |  |
| Toggle the preview pane | Test: `Shortcut_leads_to_its_command` |  |
| Delete while renaming | Test: `Text_fields_keep_their_keys` |  |
| Backspace in the address bar | Test: `Text_fields_keep_their_keys` |  |
| Cancel a rename | Test: `Escape_keeps_the_old_name_and_text_keys_edit_the_text` |  |

## location-navigation

| Scenario | Passed | Open |
|---|---|---|
| Open a local folder | Test: `Typed_address_with_an_environment_variable`; App: `dialogs` |  |
| Open a network share | App: `dialogs` |  |
| Open an unsupported virtual location | Test: `Rejects_what_the_app_cannot_show` |  |
| Path does not exist | Test: `Failed_navigation_explains_and_stays`, `Missing_folder` |  |
| Network share does not respond | Test: `Slow_folder_can_be_cancelled_and_does_not_block_others`; App: `network` |  |
| Open folder is removed | Test: `Deleted_folder_leads_to_the_nearest_existing_parent` |  |
| Go back | Test: `Going_back_restores_selection_and_scroll_position` |  |
| New navigation clears forward history | Test: `New_navigation_clears_the_forward_history` |  |
| Go up from a folder | Test: `Up_selects_the_folder_just_left` |  |
| Go up from a drive root | Test: `Up_from_a_drive_leads_to_this_pc` |  |
| Click a segment | Test: `Address_shows_segments_that_can_be_clicked` |  |
| Pick a sibling folder | Test: `Arrow_of_a_segment_lists_its_subfolders` |  |
| Type a path with an environment variable | Test: `Typed_address_with_an_environment_variable` |  |
| Expand a folder | Test: `Expanding_a_folder_in_the_tree_does_not_navigate` |  |
| Open from the navigation pane | Test: `Clicking_a_folder_in_the_pane_opens_it_in_the_current_tab` |  |
| Drive capacity | Test: `This_pc_shows_drives_with_label_and_space` |  |
| Plug in a USB drive | - | Plug in a USB drive |
| First start | Test: `First_start_uses_the_default_pins_only_once`, `Quick_access_defaults_are_in_order` |  |
| No Screenshots folder | Test: `Missing_known_folders_are_left_out` |  |
| Pin a folder | Test: `Folders_are_pinned_from_the_windows_menu` |  |
| Unpin a folder | Test: `Pin_is_removed_on_the_quick_access_page`, `Pins_change_in_all_windows` |  |
| Drop between pins | Test: `Folders_are_pinned_by_dropping_them_on_quick_access` |  |
| Show the position | Test: `Folders_are_pinned_by_dropping_them_on_quick_access` |  |
| Drop on the heading | Test: `Folders_are_pinned_by_dropping_them_on_quick_access` |  |
| Drop several folders | Test: `Folders_are_pinned_by_dropping_them_on_quick_access` |  |
| Drag from another program | Test: `Folders_are_pinned_by_dropping_them_on_quick_access` |  |
| Folder is already pinned | Test: `Folders_are_pinned_by_dropping_them_on_quick_access` |  |
| Drag files | Test: `Folders_are_pinned_by_dropping_them_on_quick_access` |  |

## shell-context-menu

| Scenario | Passed | Open |
|---|---|---|
| Menu for a file | App: `menu` | Compare with Explorer's classic menu |
| Menu for several items | Test: `Holding_shift_adds_entries_and_several_items_share_a_menu` |  |
| Submenu from an installed program | App: `create` | Use the 7-Zip submenu |
| Installed program does not respond | Test: `Work_that_hangs_is_given_up_and_later_work_does_not_wait_for_it`, `Own_menu_has_only_commands_of_the_app`; App: `menu-speed`, while Google Drive's extension hung |  |
| Next menu while the program is still stuck | Test: `Work_that_hangs_is_given_up_and_later_work_does_not_wait_for_it`; App: `menu-speed`, as above |  |
| Selection changes before the menu appears | Test: `Slow_menu_does_not_appear_for_an_old_selection` |  |
| Create a file from the menu | Test: `File_created_from_the_background_menu_is_renamed`; App: `create` |  |
| Rename from the menu | Test: `Commands_from_the_windows_menu_are_done_by_the_app` |  |
| Open a folder from the menu | Test: `Commands_from_the_windows_menu_are_done_by_the_app` |  |
| Undo a delete from the menu | Test: `Delete_from_the_windows_menu_can_be_undone` |  |
| Pin a folder from the menu | Test: `Folders_are_pinned_from_the_windows_menu` |  |
| Pins differ from Windows Explorer | Test: `Own_entry_takes_the_place_of_the_windows_one`, `Real_menus_have_only_the_own_entry` |  |
| Unpin on the Quick access page | Test: `Pin_is_removed_on_the_quick_access_page` |  |
| Several folders | Test: `Folders_are_pinned_from_the_windows_menu` |  |
| Pin the open folder | Test: `Open_folder_is_pinned_from_the_background_menu` |  |
| Selection includes a file | Test: `Folders_are_pinned_from_the_windows_menu` |  |
| Shift and right-click | Test: `Holding_shift_adds_entries_and_several_items_share_a_menu` |  |

## tabs-and-windows

| Scenario | Passed | Open |
|---|---|---|
| Open a new tab | Test: `Opening_switching_and_closing` |  |
| Open a folder in a new tab | Test: `Middle_click_opens_a_folder_in_a_background_tab` |  |
| Close the last tab | Test: `Closing_the_last_tab_closes_the_window` |  |
| Drag within the tab strip | Test: `Tabs_change_places_while_they_are_dragged` |  |
| Drop a tab on the desktop | Test: `Pulling_a_tab_out_makes_a_window_that_follows_the_pointer` | Drag with the mouse |
| Drag the only tab of a window | Test: `Dragging_the_only_tab_moves_the_window` | Drag with the mouse |
| Drop on another tab strip | Test: `Merging_into_another_window` | Drag with the mouse |
| Merge the last tab | Test: `Merging_into_another_window` | Drag with the mouse |
| Windows on displays with different scaling | - | Needs displays with different scaling |
| Press Escape while dragging | Test: `Escape_during_a_drag_restores_the_order`, `Cancelling_after_pulling_out_puts_the_tab_back` | Drag with the mouse |
| Move while loading | Test: `Moving_a_loading_tab_does_not_start_over` |  |
| Launch again | Test: `Later_starts_pass_their_arguments_to_the_first`; App: `window` |  |
| Launch with a folder | App: `window` |  |
| Close the last window while copying | App: `closing`, `running` |  |

# Git integration

Every scenario of `add-git-integration`, 2026-12-29. 79 scenarios: 74 passed, 5 with an open part.

## file-preview (changed)

| Scenario | Passed | Open |
|---|---|---|
| Select a file | Test: `Text_follows_the_selection` |  |
| No single file selected | Test: `Text_follows_the_selection` |  |
| No single file selected in a repository | Test: `Selection_decides_between_file_and_repository` |  |
| Hidden pane | Test: `Hidden_pane_reads_only_the_branch` |  |

## git-repository

| Scenario | Passed | Open |
|---|---|---|
| Open a subfolder | Test: `Only_what_is_visible_is_read`, `Repository_is_found_from_every_kind_of_folder` |  |
| Outside a repository | Test: `Outside_of_repositories_nothing_is_shown` |  |
| Worktree or submodule | Test: `Worktree_sees_its_own_branch_and_commits`, `Repository_is_found_from_every_kind_of_folder` |  |
| Git refuses the repository | Test: `Refused_repository_shows_what_git_says` |  |
| No git | Test: `Without_git_the_folder_is_shown_as_usual` |  |
| Ahead and behind | Test: `Branch_button_shows_the_branch_and_its_counts` |  |
| No branch | Test: `Branch_button_shows_the_branch_and_its_counts` |  |
| Empty repository | Test: `Outside_of_repositories_nothing_is_shown` |  |
| Commit in a terminal | Test: `Changes_by_other_programs_are_seen`; App: `git` |  |
| Refresh | Test: `F5_finds_a_new_repository` |  |
| Commit during a refresh | Test: `Reading_neither_disturbs_other_programs_nor_runs_hooks` |  |
| Rename the repository folder | Test: `Root_can_be_renamed_while_it_is_watched`; App: `git` |  |
| Git in the opened folder | Test: `Git_comes_from_the_first_allowed_entry_of_the_path` |  |
| Relative or inner PATH entry | Test: `Git_comes_from_the_first_allowed_entry_of_the_path`, `Entry_that_leads_into_the_repository_is_ignored` |  |
| Harmful setting | Test: `Reading_runs_nothing`, `Changing_the_repository_runs_nothing`, `Connecting_runs_nothing` |  |
| Credential manager | Test: `Credential_helpers_of_the_user_are_asked` | Sign in with Git Credential Manager |
| Setting cannot be neutralized | Test: `Files_that_need_a_filter_of_the_repository_are_refused`, `Remote_that_names_a_program_is_refused` |  |
| Refresh in an approved repository | Test: `Approved_hooks_run_with_commands_and_never_while_reading` |  |
| Continue without hooks | Test: `User_decides_about_hooks`, `Approval_lasts_until_it_is_withdrawn` |  |
| Cancel | Test: `Message_is_kept_after_cancel_failure_and_leaving` |  |
| No matching hook | Test: `Hooks_a_command_would_run_are_found` |  |
| Approve | Test: `Approval_lasts_until_it_is_withdrawn` |  |
| Another copy | Test: `Approval_lasts_until_it_is_withdrawn` |  |
| Changed hooks | Test: `Approval_lasts_until_it_is_withdrawn` |  |
| Withdraw approval | Test: `Approval_lasts_until_it_is_withdrawn` |  |

## git-history

| Scenario | Passed | Open |
|---|---|---|
| Open a repository | Test: `Hidden_pane_reads_only_the_branch` |  |
| Select a file and clear the selection | Test: `Selection_decides_between_file_and_repository` |  |
| Select a folder | Test: `Selection_decides_between_file_and_repository` |  |
| Hidden pane | Test: `Hidden_pane_reads_only_the_branch` |  |
| Merge | Test: `Merge_leads_to_both_parents`, `Merge_with_three_parents` |  |
| Branches and tags | Test: `History_can_be_used_with_the_keyboard`; pictures compared with the mockup |  |
| Many parallel branches | Test: `Wide_graph_leaves_room_for_the_subjects` |  |
| Empty repository | Test: `Outside_of_repositories_nothing_is_shown` |  |
| No profile picture | Test: `Initials_come_from_the_name`, `Colors_belong_to_authors` |  |
| Branch lines | Pictures compared with the mockup |  |
| Not decided yet | Test: `Pictures_are_requested_only_after_consent`; App: `git` |  |
| Decline | Test: `Pictures_are_requested_only_after_consent` |  |
| Turn off again | Test: `Pictures_are_requested_only_after_consent` |  |
| Known author | Test: `Answers_are_remembered_for_a_week_also_after_a_restart` |  |
| Offline | Test: `Offline_is_tried_again_later` |  |
| Scroll to older commits | Test: `Older_commits_are_added_and_stay_when_new_ones_arrive`; App: `git-speed` |  |
| New commit while scrolled down | Test: `Commits_in_view_stay_when_new_ones_arrive` |  |
| Select a commit | Test: `Details_of_normal_first_and_merge_commits` |  |
| Merge commit | Test: `Details_of_normal_first_and_merge_commits` |  |
| Late result | Test: `Nothing_arrives_after_leaving` |  |
| Keyboard | Test: `History_can_be_used_with_the_keyboard` |  |
| Screen reader | Test: `History_can_be_used_with_the_keyboard`; App: `git` | Listen with Narrator |

## git-commands

| Scenario | Passed | Open |
|---|---|---|
| Fetch | Test: `Fetch_updates_only_remote_branches`; App: `git` |  |
| No conflicts | Test: `Pull_moves_the_branch_forward`, `Pull_follows_the_users_settings` |  |
| Git needs a decision | Test: `Pull_without_a_configured_method_changes_nothing` |  |
| Conflicts after a pull | Test: `Pull_with_conflicts_can_be_aborted` |  |
| Abort | Test: `Pull_with_conflicts_can_be_aborted`, `Conflicts_can_be_aborted` |  |
| Finished in a terminal | Test: `Merge_can_be_finished_in_a_terminal` |  |
| New branch | The question only: Test: `Push_asks_for_one_of_several_remotes` | Pushing was never run: `GitPushTests`, or by hand |
| Remote has newer commits | - | Pushing was never run: `GitPushTests`, or by hand |
| Remote branch | Test: `Switch_to_local_and_remote_branches`, `Branch_menu_filters_switches_and_creates` |  |
| Uncommitted changes in the way | Test: `Switch_never_overwrites_changes` |  |
| Invalid name | Test: `Branch_names_are_checked`, `Branch_menu_filters_switches_and_creates` |  |
| Paste an address | Test: `Pasted_address_is_cloned_and_opened` | Clone from a real server |
| Folder exists | Test: `Pasted_address_is_cloned_and_opened` |  |
| Cancel or failure | Test: `Clone_can_be_cancelled_and_other_text_does_nothing`, `Failed_clone_leaves_nothing_behind`, `Unfinished_clone_is_deleted_when_the_app_ends` |  |
| Files in the clipboard | Test: `Files_in_the_clipboard_come_first` |  |
| No origin yet | Test: `Pasted_address_becomes_origin_after_a_question` |  |
| Other origin | Test: `Pasted_address_becomes_origin_after_a_question` |  |
| Decline | Test: `Pasted_address_becomes_origin_after_a_question` |  |
| Open a listed file | Test: `Listed_file_opens_in_its_folder` |  |
| Nothing changed | Test: `Commit_takes_the_ticked_files` |  |
| Some files ticked | Test: `Commit_takes_the_ticked_files` |  |
| File staged elsewhere | Test: `Commit_contains_exactly_the_ticked_files` |  |
| List changes while ticking | Test: `Commit_takes_the_ticked_files` |  |
| Missing message or files | Test: `Commit_takes_the_ticked_files` |  |
| Commit fails | Test: `Refused_commit_leaves_everything_as_it_was`, `Message_is_kept_after_cancel_failure_and_leaving` |  |
| Slow remote | Test: `Running_command_is_shown_in_every_window_and_can_be_cancelled` |  |
| Same repository in two tabs | Test: `Two_views_share_state_and_commands`, `Running_command_is_shown_in_every_window_and_can_be_cancelled` |  |
| Sign-in fails | Test: `Missing_sign_in_fails_instead_of_waiting`, `Failure_is_shown_without_the_password` |  |

# Explorer conveniences

Every scenario of `add-explorer-conveniences`, 2026-12-29. 26 scenarios: 24 passed, 2 with an open part.

## explorer-appearance (changed)

| Scenario | Passed | Open |
|---|---|---|
| Registered file type | Test: `Colors_are_multiplied_with_their_alpha`; see also above | Compare the icons with Explorer |
| Profile folder and Screenshots in Quick access | Test: `Only_the_profile_and_screenshots_have_symbols_and_only_in_quick_access`; pictures at 100%, 150% and 200%, light and dark |  |
| Folder was moved | Test: `Only_the_profile_and_screenshots_have_symbols_and_only_in_quick_access`, `Defaults_are_the_folders_of_the_first_start` |  |
| The same folders elsewhere | Test: `Only_the_profile_and_screenshots_have_symbols_and_only_in_quick_access` |  |

## external-editor

| Scenario | Passed | Open |
|---|---|---|
| Open a folder | Test: `Opens_the_shown_folder_and_not_the_selected_one`; by hand |  |
| Subfolder is selected | Test: `Opens_the_shown_folder_and_not_the_selected_one` |  |
| Unusual paths | Test: `Folder_reaches_the_program_unchanged_with_a_clean_environment`; by hand |  |
| No folder is shown | Test: `Disabled_where_no_folder_is_shown` |  |
| VS Code cannot be started | Test: `Failure_is_shown_with_its_reason`, `Program_that_cannot_be_started_gives_the_reason` |  |
| Screen reader | Test: `Opens_the_shown_folder_and_not_the_selected_one`; App: `window` |  |
| Not installed | Test: `Button_follows_installing_and_removing_in_all_windows`, `Every_place_is_searched_in_order` |  |
| Not in PATH | Test: `Every_place_is_searched_in_order`; App: `window` | An installation for one user only was not available for testing |
| Installed while the app is running | Test: `Button_follows_installing_and_removing_in_all_windows` |  |
| Close the app | By hand |  |
| App was started from a VS Code terminal | Test: `Folder_reaches_the_program_unchanged_with_a_clean_environment`; by hand |  |

## location-navigation (added)

| Scenario | Passed | Open |
|---|---|---|
| Pin a folder | Test: `Only_folders_pinned_by_the_user_show_a_pin` |  |
| Default folders | Test: `Only_folders_pinned_by_the_user_show_a_pin` |  |
| Narrow pane | Test: `Pin_stays_visible_next_to_a_long_name_and_can_be_clicked` |  |
| Click the pin | Test: `Pin_stays_visible_next_to_a_long_name_and_can_be_clicked` |  |
| Screen reader | Test: `Only_folders_pinned_by_the_user_show_a_pin` |  |

## tabs-and-windows (changed)

| Scenario | Passed | Open |
|---|---|---|
| Open a new tab | Test: `Opening_switching_and_closing`; App: `session` |  |
| Open a new tab from a page | Test: `New_tab_shows_the_same_page` |  |
| New tab starts fresh | Test: `New_tab_starts_fresh` |  |
| Location has become unavailable | Test: `New_tab_for_a_deleted_folder_shows_this_pc_and_an_error` |  |
| Open a folder in a new tab | Test: `Middle_click_opens_a_folder_in_a_background_tab` |  |
| Close the last tab | Test: `Closing_the_last_tab_closes_the_window`; App: `session` |  |

## file-preview (rich previews)

| Scenario | Passed | Open |
|---|---|---|
| Small icon | Test: `Small_icon_fills_the_space_and_is_sharp` |  |
| Pane is enlarged | Test: `Image_is_requested_again_when_there_is_clearly_more_space` |  |
| Drawing close to the pane color | Test: `Background_only_if_the_drawing_would_be_invisible`; pictures in light and dark |  |
| Damaged SVG | Test: `Damaged`, `Message_of_a_plugin` |  |
| Source file | Test: `Source_code`, `Source_file_has_colors_and_follows_the_theme_without_a_new_request` |  |
| File recognized by name | Test: `Source_code` |  |
| Unknown language | Test: `Nothing_to_color` |  |
| Coloring takes too long | Test: `Used_up_budget_gives_no_colors_and_does_not_block_the_next_one`, `One_very_long_line_ends_in_time` |  |
| Theme changes during a preview | Test: `Source_file_has_colors_and_follows_the_theme_without_a_new_request`, `Theme_change_keeps_the_page`; by hand |  |
| Contrast theme | Test: `Contrast_themes_have_one_color`; pictures in contrast |  |
| Project description | Test: `Every_kind_of_block`, `Elements`; pictures in light, dark and contrast |  |
| Code block with a language | Test: `Every_kind_of_block`, `Names_in_documents` |  |
| Copy from the page | Test: `Selecting_and_copying` |  |
| Embedded HTML | Test: `Html` |  |
| Very long page | Test: `Long_page_is_cut_between_blocks`, `Shortened_page_has_a_note` |  |
| Web link | Test: `Web_link_with_the_mouse`, `Links_with_the_keyboard`; by hand |  |
| Address is visible | Test: `Web_link_with_the_mouse`, `Real_address` |  |
| Link to a local file | Test: `Links_to_local_files_only_show_them` |  |
| Link to a heading | Test: `Link_to_a_heading` |  |
| Missing target or other kind of link | Test: `Other_links_do_nothing` |  |
| Picture from the internet | Test: `Every_kind_of_block`, `Refused_pictures_are_never_opened` |  |
| Picture next to the file | Test: `Picture_beside_the_page`, `Pictures_beside_the_file` |  |
| Path to another computer | Test: `Only_relative_paths`, `Refused_pictures_are_never_opened`, `Nothing_outside_of_the_file_is_touched` |  |
| SVG with external content | Test: `Nothing_outside_of_the_file_is_touched` |  |
| Senseless or endless data | Test: `Harmful_data_of_a_plugin_is_made_harmless`, `Senseless_data`, `Broken_description_of_a_plugin_affects_nobody` |  |
| Large results | Test: `Very_long_page_is_built_in_steps_and_limited`, `Table`; App: `preview-speed`, `preview-keys` |  |
| Consistent display | Test: `Text_follows_the_selection` |  |
| Consistent colors | Test: `Source_file_has_colors_and_follows_the_theme_without_a_new_request` |  |
| Contract crosses a process boundary | Test: `Every_block_survives_the_conversion_to_bytes` |  |

## git-repository, git-commands and tabs-and-windows (added with the rich previews)

| Scenario | Passed | Open |
|---|---|---|
| Repository on GitHub | Test: `Origin_is_shown_and_opens_in_the_browser`, `Website_of_a_remote`; by hand |  |
| Origin without a website | Test: `Website_of_a_remote` |  |
| No origin | Test: `Origin_is_shown_and_opens_in_the_browser` |  |
| Unexpected error | Test: `Command_ends_with_a_message_after_an_unexpected_error` |  |
| Error after a click | Test: `Errors_are_shown_and_written_until_there_are_too_many`; App: `old-settings`, with the error still in the program |  |
| Settings of an earlier version | Test: `Entries_an_earlier_version_did_not_have_get_their_defaults`; App: `old-settings` |  |

## app-settings and F12

| Scenario | Passed | Open |
|---|---|---|
| Open with the button | Test: `Opens_and_closes_in_every_way` |  |
| Return to the files | Test: `Files_are_as_before_after_closing` |  |
| Use the tabs | Test: `Using_tabs_closes_the_page` |  |
| Restart | Test: `Session_comes_back_without_the_page` |  |
| Press Delete | Test: `No_shortcut_reaches_the_files` |  |
| Drop files | Test: `Extra_mouse_buttons_and_drops_do_nothing` |  |
| Change an option on the page | Test: `Options_are_the_same_everywhere` |  |
| Change an option elsewhere | Test: `Options_are_the_same_everywhere` |  |
| Profile pictures | Test: `Opening_the_page_decides_nothing` |  |
| Remove a repository | Test: `Hooks_can_be_forbidden_again` |  |
| Repository no longer exists | Test: `Hooks_can_be_forbidden_again` |  |
| No repositories | Test: `Hooks_can_be_forbidden_again` |  |
| Keyboard only | Test: `Keyboard_and_screen_reader_reach_every_option_in_the_smallest_window` | Listen with Narrator |
| Small window | Test: `Keyboard_and_screen_reader_reach_every_option_in_the_smallest_window`; pictures in light, dark and contrast |  |
| Open and close the settings with F12 | Test: `Opens_and_closes_in_every_way` |  |
| Press F12 in a text field | Test: `Files_are_as_before_after_closing` |  |

## terminal

The tests start the real programs without a window, with a stand-in for Claude Code.

| Scenario | Passed | Open |
|---|---|---|
| Open a folder | Test: `Powershell_and_claude_code_open_in_the_folder`, `Buttons_open_the_shown_folder_and_not_the_selected_one`; by hand: the window comes to the front |  |
| Subfolder is selected | Test: `Buttons_open_the_shown_folder_and_not_the_selected_one` |  |
| Only Windows PowerShell is installed | Test: `Newest_powershell_is_preferred` |  |
| Start a session | Test: `Powershell_and_claude_code_open_in_the_folder`; by hand: with the real Claude Code |  |
| Leave the session | Test: `Powershell_and_claude_code_open_in_the_folder` |  |
| Not installed | Test: `Claude_code_follows_installing_and_removing` |  |
| Installed while the app is running | Test: `Claude_code_follows_installing_and_removing` |  |
| Unusual paths | Test: `Powershell_and_claude_code_open_in_the_folder` |  |
| No folder is shown | Test: `Buttons_are_disabled_where_no_folder_is_shown` |  |
| Start fails | Test: `Failures_are_shown_with_their_reason`, `What_cannot_be_started_gives_the_reason` |  |
| Screen reader | Test: `Buttons_open_the_shown_folder_and_not_the_selected_one` |  |
| Close the app | By hand |  |
| App was started from a Claude Code session | Test: `Environment_is_that_of_the_user_and_not_of_this_process` |  |

## run-scripts

| Scenario | Passed | Open |
|---|---|---|
| Script is selected | Test: `Each_script_names_its_program` |  |
| Other file | Test: `Each_script_names_its_program`, `Script_without_shown_text_is_not_offered` |  |
| Select another file | Test: `Runs_what_is_shown_and_never_what_was_shown` |  |
| Preview pane is closed | Test: `No_button_without_the_pane` |  |
| Python is not installed | Test: `Program_that_is_not_installed_is_not_offered` |  |
| Windows offers Python in its store | Test: `Python_of_the_store_does_not_count` |  |
| Only the Linux subsystem has bash | Test: `Only_bash_of_git_counts` |  |
| Script ends | Test: `Scripts_of_every_type_run_once_in_their_folder` |  |
| Unusual names | Test: `Scripts_of_every_type_run_once_in_their_folder` |  |
| Script is on a network share | Test: `Scripts_on_a_network_share` |  |
| Close the app | By hand |  |
| Start fails | Test: `Failure_to_run_is_shown`, `What_cannot_be_started_gives_the_reason` |  |
| Double-click a script | Test: `Double_click_in_the_list_opens_the_file` |  |
| Keyboard | Test: `Keys_run_it_only_from_the_button` |  |
| Downloaded script | Test: `Downloaded_script_needs_an_answer_every_time`, `Mark_of_a_downloaded_file` |  |
| Script without the mark | Test: `Runs_what_is_shown_and_never_what_was_shown`, `Mark_of_a_downloaded_file` |  |
| Policy forbids scripts | Test: `Execution_policy_is_left_alone` | On a computer with such a policy |

## status-bar, and what changed with it

App means the check `status-bar`. The colors, both styles and contrast themes are also in the pictures of `PictureTests.StatusBar`.

| Scenario | Passed | Open |
|---|---|---|
| Repository with changes | Test: `Repository_at_a_glance`, `States_of_a_repository`; App |  |
| Outside a repository | Test: `Repository_at_a_glance`; App |  |
| Conflicts | Test: `States_of_a_repository`; App |  |
| Git refuses the repository | Test: `Refused_repository_shows_the_message_on_a_click` |  |
| Up to date | Test: `States_of_a_repository`; App |  |
| New branch | Test: `Branch_without_an_upstream`; App |  |
| Switch the branch | Test: `Branch_segment_opens_the_menu_and_follows_the_branch`; App |  |
| No branch | Test: `Branch_segment_opens_the_menu_and_follows_the_branch`, `Words_instead_of_signs` |  |
| Push | Test: `Ahead_and_behind_offers_the_remote_commands`, with Fetch |  |
| Command not possible | Test: `Unfinished_merge_disables_pull_in_the_menu` |  |
| Pane closed, file selected | Test: `Changes_are_shown_on_a_click`; App |  |
| Select all | Test: `Left_segments_select` |  |
| Slow pull | Test: `Percentage_comes_from_git` | Watch it with a large repository |
| Progress unknown, short command | Test: `Running_command_replaces_ahead_and_behind_and_can_be_canceled` |  |
| Clone outside a repository, several at once | Test: `Clone_outside_of_a_repository_and_a_fetch`; App |  |
| After copying files | Test: `Free_space_follows_changed_files`, `Drive_is_read_once_in_five_seconds_and_after_the_last_change` |  |
| No single drive | Test: `Only_places_with_a_drive_letter_have_free_space` |  |
| Smallest window during a conflict, shortened name | Test: `What_matters_stays_in_the_smallest_window` |  |
| Contrast theme | Test: `Contrast_theme_uses_boxes_in_both_styles` |  |
| Keyboard only | Test: `One_tab_stop_with_arrow_keys` |  |
| Screen reader | Test: `Names_are_words_and_only_the_selection_is_announced` | Listen to it with Narrator |
| First start after the update | Test: `Earlier_settings_get_the_defaults` |  |
| Turn off, turn on again | Test: `Powerline_off_changes_every_window`, `Every_option_of_the_page_works_and_keeps_its_value`; App |  |
| Defaults | Test: `Everything_is_on_at_first` |  |
| Subtle | Test: `Bar_stays_below_the_settings_page_without_clicks` |  |
| Turn off the changes | Test: `Changes_are_only_read_while_someone_sees_them`, `Options_leave_segments_out` |  |
| Turn off the progress | Test: `Running_command_is_shown_in_every_window_and_can_be_cancelled` |  |
| Hint about large repositories | Test: `Every_option_of_the_page_works_and_keeps_its_value` |  |
| Status bar below the page | Test: `Bar_stays_below_the_settings_page_without_clicks` |  |
| Selection turned off | Test: `Left_segments_select` |  |
| Branch in the command bar | Test: `Branch_and_remote_buttons_appear_where_the_user_wants`; App |  |

## solution-overview, and what changed with it

App means the check `solution`. The look in all themes and at the smallest width is in the pictures of `PictureTests.Solution`.

| Scenario | Passed | Open |
|---|---|---|
| Folder of a project | Test: `Solutions_are_found_upwards_until_the_root_of_the_repository`, `Open_projects` |  |
| Outside a repository, no git | Test: `Solution_outside_of_a_repository`, `Repository_without_git`; App |  |
| No solution, solution above the repository | Test: `No_solution`, `Solutions_are_found_upwards_until_the_root_of_the_repository` |  |
| Two solutions in one folder | Test: `Choose_another_solution` |  |
| Open a project from the tree | Test: `Open_projects` |  |
| Nested solution folders | Test: `Folders_and_projects`, `Fold_and_unfold` |  |
| Missing project, damaged project | Test: `Damaged_missing_too_large_and_other_files`, `Solution_outside_of_a_repository` |  |
| Damaged solution | Test: `Damaged_solution`, `Choose_another_solution` |  |
| Follow a dependency, projects that use each other | Test: `Fold_and_unfold` |  |
| Central versions | Test: `Versions_of_packages`, `Everything_supported_is_the_same_as_for_msbuild` |  |
| Dependency and version from shared settings | Test: `Shared_settings_and_their_imports`, `Package_for_tests_makes_a_test_project` |  |
| No dependencies | Test: `Solution_outside_of_a_repository`, `Screen_readers` |  |
| Several versions | Test: `Frameworks`, `Several_frameworks`, `Solution_outside_of_a_repository` |  |
| Windows version | Test: `Open_projects` |  |
| No global.json | Test: `Version_of_the_sdk` |  |
| Unknown framework, unknown and unmet conditions | Test: `Frameworks`, `Removed_updated_and_conditional_packages` |  |
| Search for a package, nothing found, clear the search | Test: `Search_for_projects_and_packages`; App |  |
| Click a project, folder inside a project, who uses it, outside of all | Test: `Open_projects`; App |  |
| Only unfold | Test: `Fold_and_unfold` |  |
| Harmful project | Test: `Nothing_is_touched_outside_and_nothing_runs`; App |  |
| Path to another computer | Test: `Nothing_is_touched_outside_and_nothing_runs`, `Plain_paths` | A `.slnx` that is itself a link: the test needs the developer mode of Windows |
| Without the SDK | fex reads the files itself and starts nothing | On a computer without the SDK |
| Package added elsewhere | Test: `Changes_appear_and_the_tree_stays`; App |  |
| Shared settings above the solution | Test: `Changes_appear_and_the_tree_stays` reads everything again with F5, `Changed_shared_file` |  |
| Rename the folder | Test: `Folder_of_a_shown_solution_can_be_renamed`; App |  |
| Large solution | `docs/performance.md` |  |
| Hidden pane | Test: `Hidden_pane_reads_nothing` |  |
| Late result | Test: `Only_the_last_solution_is_shown` |  |
| Keyboard | Test: `Keyboard`; App |  |
| Screen reader | Test: `Screen_readers`; App | Listen to it with Narrator |
| Preview pane outside of a repository | Test: `Solution_outside_of_a_repository`, `No_solution` |  |
| Solution was used last, repository without a solution | Test: `Views_of_a_repository_with_a_solution`, `View_used_last_counts_in_every_window_and_after_a_restart`, `Slow_git` |  |
| Git refuses a repository with a solution | Test: `Refused_repository_with_a_solution` |  |

## taskbar-jump-list

App means the check `jump-list`. It starts the published app with the arguments of an entry. The real taskbar was not used yet.

| Scenario | Passed | Open |
|---|---|---|
| Open the Jump List | Test: `Follows_the_pins`, `Writes_replaces_empties_and_deletes`; the published app wrote all pins in their order | Look at it in the taskbar |
| More pins than entries | Test: `First_ones_are_shown_if_there_are_too_many` |  |
| Folders with the same name | Test: `Everything_can_be_read_back` | See the tooltip |
| No pins | Test: `Follows_the_pins`, `Writes_replaces_empties_and_deletes` |  |
| Pin, unpin, move | Test: `Follows_the_pins`, `Pins_and_the_option_reach_the_menu` |  |
| App is not running | Test: `Last_change_is_written_before_the_app_ends` | Look at it in the taskbar |
| Choose a folder while the app is running, while it is not | App | The focus, with a click in the taskbar |
| Root of a drive | Test: `Arguments_reach_a_program_unchanged`; App |  |
| Folder no longer exists | App |  |
| Remove an entry | Test: `Removed_folder_stays_away_but_pinned` | "Remove from this list" in Windows |
| Restart, pin again | Test: `Removed_folder_stays_away_but_pinned`, `Pinning_again_quickly_brings_it_back` |  |
| Turn off, turn on again | Test: `Option_turns_it_off_and_on`, `Removal_is_kept_while_the_option_is_off`, `Pins_and_the_option_reach_the_menu` |  |
| Windows refuses the group | Test: `Refused_group_is_committed_and_another_failure_is_not` |  |
| Pinned network folder is unreachable | Test: `Unreachable_and_missing_folders_cause_no_delay` |  |
| Copy without setup | The published app wrote its list; Test: `Program_without_an_id_leaves_it_to_windows` |  |
| Test profile | Test: `Only_a_test_profile_has_none`, `Copy_for_testing_changes_nothing`; App |  |
| Uninstall | Test: `Writes_replaces_empties_and_deletes`, `Uninstalling_runs_every_step` | With an installed copy |

## claude-sessions, and what changed with it

App means the check `claude`: the published app on the invisible desktop, and a real background session of Claude Code 2.1.358 in a
temporary folder. By hand means the exact command of the terminal window, run in an invisible console with the real Claude Code. The
button and "Open" were not pressed in the published app, because Windows Terminal would have appeared on the user's screen.

| Scenario | Passed | Open |
|---|---|---|
| Sessions from different places | Test: `Recorded_states`, `List_shows_all_sessions_in_groups` |  |
| Open from the command bar | Test: `Empty_list_says_so_and_opens_with_powerline_off`; App |  |
| Nothing is running | Test: `Empty_list_says_so_and_opens_with_powerline_off` |  |
| Session without a name | Test: `Session_without_a_name_is_called_like_its_folder`; App |  |
| Session in another folder needs the user, old session that was waiting | Test: `Order_of_the_list`, `List_shows_all_sessions_in_groups` |  |
| Permission | Test: `Recorded_states`, `List_shows_all_sessions_in_groups`; pictures |  |
| Unknown state | Test: `Unknown_and_wrong_values_spoil_only_their_entry` |  |
| Subfolder of a repository, outside of repositories, similar names, no folder | Test: `Sessions_that_belong_to_a_folder`, `Sessions_of_a_repository_belong_to_its_subfolders` |  |
| Come back to a session | Test: `Sessions_are_opened_again`; by hand | "Open" in the published app |
| Session is not running | Test: `Sessions_are_opened_again` | With the real Claude Code |
| Folder is gone | Test: `Sessions_are_opened_again` |  |
| Stop a working session | Test: `Only_working_sessions_are_asked_about_before_stopping`, `Question_disappears_when_the_work_is_done` |  |
| Stop a waiting or finished session | Test: `Only_working_sessions_are_asked_about_before_stopping`; App |  |
| Stopping fails | Test: `Only_working_sessions_are_asked_about_before_stopping`, `Stop_gives_the_reason_if_it_fails` |  |
| Session in a terminal | Test: `List_shows_all_sessions_in_groups` |  |
| Go to a folder that is open in a tab, or not | Test: `Goes_to_the_folder_in_its_tab_or_a_new_one` |  |
| Marks on tabs: two sessions, restored tab, screen reader | Test: `Tabs_show_the_most_urgent_state`, `Restored_tab_is_not_touched_for_its_mark`; App | Listen with Narrator |
| Return to the app, app in the background | Test: `Looks_only_while_a_window_is_active`, `Asks_nothing_without_an_active_window_or_without_claude_code` | With the real windows |
| Session from the app needs the user | Test: `Signal_of_a_session_is_noticed`, `Hook_writes_the_signal`; App: 1.9 s after the report |  |
| List stays usable | Test: `Update_keeps_the_list_open_and_the_focus_in_place` |  |
| Claude Code does not answer | Test: `Slow_request_is_ended`, `Program_that_hangs_is_ended_with_its_children` |  |
| User has hooks | The hooks are in a file of their own, which Claude Code adds to the user's | A session with a hook of the user |
| Old version | Test: `Without_background_sessions_everything_is_as_before`, `What_is_no_list_gives_nothing` |  |
| One failure | Test: `Single_failures_keep_what_is_known`, `List_closes_when_sessions_are_no_longer_available` |  |
| Keyboard only, screen reader | Test: `Update_keeps_the_list_open_and_the_focus_in_place`, `List_shows_all_sessions_in_groups`, `List_fits_into_the_smallest_window` | Listen with Narrator |
| Start a session | Test: `Button_starts_a_background_session`, `New_session_is_started_in_the_folder_and_shown`; by hand | The button in the published app |
| Close the window | By hand |  |
| Claude edits a file | By hand | A second try without the setting, to compare |
| Leave the session | Test: `New_session_is_started_in_the_folder_and_shown`, `Session_that_does_not_start_is_not_shown` |  |
| Folder is not trusted yet | By hand |  |
| No background sessions | Test: `Without_background_sessions_everything_is_as_before` |  |
| Segment: needs the user, elsewhere, none, click | Test: `Segment_counts_only_the_open_folder`, `Claude_sessions`; App |  |
| Segment in narrow windows | Test: `Segment_is_the_last_one_to_be_left_out` |  |
| Turn off the Claude sessions | Test: `Segment_counts_only_the_open_folder`, `Option_applies_at_once_in_every_window` |  |

## git-commands and git-history (added with version tags)

| Scenario | Passed | Open |
|---|---|---|
| Enter a version | Test: `Versions_are_recognized`, `New_version_is_suggested_and_explained` | Run the push tests with `FEX_PUSH_TESTS=1`: `Only_the_new_tag_is_pushed` |
| Entered with a "v", not a version | Test: `Versions_are_recognized`, `New_version_is_suggested_and_explained` |  |
| Version: commit is not on the server, no remote | Test: `Version_needs_a_pushed_commit_and_a_remote` |  |
| Uncommitted changes | Test: `New_version_is_suggested_and_explained` |  |
| Features and fixes, only fixes, breaking change, other commits, latest version has a suffix, first version | Test: `Changes_decide_about_the_next_version`, `Commits_are_understood`, `Version_follows_from_the_commits` |  |
| Version on another branch | Test: `Commits_since_the_latest_version_of_the_branch_are_read`, `Version_on_another_branch_is_better_than_none` |  |
| Changes since the latest version, nothing that users notice | Test: `Version_follows_from_the_commits`, `Changes_are_summed_up` |  |
| Only create | Test: `Tag_is_created_at_any_commit`, `Tag_can_stay_here` |  |
| Create and push |  | Run the push tests with `FEX_PUSH_TESTS=1`: `Only_the_new_tag_is_pushed` |
| Invalid name, name is taken here | Test: `Tag_names_are_checked`, `Existing_tag_stays_at_its_commit` |  |
| Tag: commit is not on the server | Test: `Pushing_a_tag_asks_about_the_remote_and_an_unpushed_commit` | Run the push tests with `FEX_PUSH_TESTS=1`: `Tag_of_an_unpushed_commit_leaves_the_branch` |
| Tag: no remote | Test: `Tag_can_stay_here` |  |
| Unfinished operation | Test: `Conflicts_can_be_aborted`, `Older_commit_can_be_tagged` |  |
| Name is taken on the server |  | Run the push tests with `FEX_PUSH_TESTS=1`: `Tags_on_the_server_are_never_overwritten` |
| Several remotes | Test: `Version_needs_a_pushed_commit_and_a_remote`, `Pushing_a_tag_asks_about_the_remote_and_an_unpushed_commit` |  |
| Other tags, already on the server |  | Run the push tests with `FEX_PUSH_TESTS=1`: `Only_the_new_tag_is_pushed` |
| Push fails, push again |  | Run the push tests with `FEX_PUSH_TESTS=1`: `Failed_push_of_a_tag_can_be_repeated`, `Cancelled_push_of_a_tag_can_be_repeated`, `Failed_push_of_a_version_says_how_to_repeat_it` |
| Tag an older commit, not possible at the moment | Test: `Older_commit_can_be_tagged` |  |
