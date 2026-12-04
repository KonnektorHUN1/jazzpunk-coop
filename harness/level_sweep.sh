#!/bin/sh
# Presence test (two_clients.sh) on every story level, one after another. Prints one line per level.
# usage: sh level_sweep.sh [levels...]
H=$(cd "$(dirname "$0")" && pwd)
LEVELS=${*:-"Subway_Station_D_01 Russian_Consolate_D_01 Subway_Part_Deux koi_pond_03 Sushi_Alley_02g Temple_01 Subway_Part_Trois tiki_hotel_2 Wetworks_03 tiki_hotel_night_1 travel_map Subway_Part_Quatre bachelor_pad_02 pizza Director_Intestines_01 beatUpCar tiki_hotel_room_separated_1 highway groceryStore"}
for L in $LEVELS; do
  r=$(sh "$H/two_clients.sh" "$L" "out_sweep/$L" 2>&1)
  s=$(echo "$r" | grep SUMMARY); f=$(echo "$r" | grep -E "^FAIL" | cut -c1-110 | tr '\n' ';')
  echo "$L | ${s:-no summary} | $f"
done
