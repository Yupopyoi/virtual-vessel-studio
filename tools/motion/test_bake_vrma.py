"""Tests of bake_vrma's pure steps: python -I -m unittest discover -s tools/motion -v"""
import math
import os
import sys
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import bake_vrma  # noqa: E402


def turn_about_z(degrees):
    half = math.radians(degrees) / 2
    return (0.0, 0.0, math.sin(half), math.cos(half))


def angle(a, b):
    dot = abs(sum(x * y for x, y in zip(a, b)))
    return math.degrees(2 * math.acos(min(1.0, dot)))


class PiecesTests(unittest.TestCase):
    def test_the_stretches_follow_one_another(self):
        rotations = [turn_about_z(i) for i in range(90)]
        result = bake_vrma.pieces(rotations, bake_vrma.parse_pieces('0:1,2.2:3'))
        self.assertEqual(54, len(result))
        self.assertEqual(rotations[:30], result[:30])
        self.assertEqual(rotations[72:], result[36:])

    def test_the_hands_keep_moving_through_a_skip(self):
        rotations = [turn_about_z(i * 10) for i in range(90)]
        result = bake_vrma.pieces(rotations, bake_vrma.parse_pieces('0:1,1.5:3'))
        steps = [angle(result[i], result[i + 1]) for i in range(len(result) - 1)]
        self.assertGreater(min(steps), 9.0)

    def test_the_pose_before_a_skip_blends_into_the_movement_after_it(self):
        rotations = [turn_about_z(0)] * 30 + [turn_about_z(90)] * 60
        result = bake_vrma.pieces(rotations, bake_vrma.parse_pieces('0:0.5,1.5:3'))
        steps = [angle(result[i], result[i + 1]) for i in range(len(result) - 1)]
        self.assertLess(max(steps), 20.0)
        self.assertAlmostEqual(0.0, angle(result[-1], turn_about_z(90)), places=6)

    def test_a_stretch_going_on_from_the_last_is_not_blended(self):
        rotations = [turn_about_z(i) for i in range(60)]
        result = bake_vrma.pieces(rotations, bake_vrma.parse_pieces('0:1,1:2'))
        self.assertEqual(rotations, result)

    def test_a_repeated_stretch_comes_that_many_times(self):
        rotations = [turn_about_z(i * 3) for i in range(70)]
        result = bake_vrma.pieces(rotations, bake_vrma.parse_pieces('1:2x3'))
        self.assertEqual(90, len(result))
        self.assertEqual(result[:30], result[30:60])
        self.assertEqual(result[:30], result[60:90])

    def test_a_repeated_stretch_leads_from_its_end_straight_into_its_start(self):
        # Swings back and forth whose end is 12 degrees off their start, as a recording's are.
        rotations = [turn_about_z((40 * math.sin(i * 2 * math.pi / 30)) + (i * 0.4)) for i in range(70)]
        result = bake_vrma.pieces(rotations, bake_vrma.parse_pieces('0:1x3'))
        inside = max(angle(result[i], result[i + 1]) for i in range(29))
        self.assertLessEqual(angle(result[29], result[30]), inside + 0.5)

    def test_a_loop_changes_the_stretch_by_no_more_than_its_gap(self):
        rotations = [turn_about_z(i) for i in range(40)]
        looped = bake_vrma.closed_loop(rotations, 0, 30)
        self.assertAlmostEqual(0.0, angle(looped[0], rotations[0]), places=6)
        self.assertTrue(all(angle(looped[k], rotations[k]) <= 30.0 + 1e-6 for k in range(30)))

    def test_the_stretches_are_read_with_their_repeats(self):
        self.assertEqual([(0.0, 0.8, 1), (2.07, 3.23, 4)], bake_vrma.parse_pieces('0:0.8, 2.07:3.23x4'))


class FasterTests(unittest.TestCase):
    def test_a_faster_movement_has_fewer_frames_and_the_same_ends(self):
        rotations = [turn_about_z(i) for i in range(31)]
        result = bake_vrma.faster(rotations, 1.25)
        self.assertEqual(25, len(result))
        self.assertAlmostEqual(0.0, angle(result[0], rotations[0]), places=6)
        self.assertAlmostEqual(0.0, angle(result[-1], rotations[-1]), places=6)

    def test_a_new_frame_lies_between_the_two_around_its_time(self):
        rotations = [turn_about_z(i * 10) for i in range(5)]
        result = bake_vrma.faster(rotations, 1.5)
        self.assertAlmostEqual(15.0, angle(result[1], rotations[0]), places=4)

    def test_the_recorded_speed_changes_nothing(self):
        rotations = [turn_about_z(i) for i in range(10)]
        self.assertEqual(rotations, bake_vrma.faster(rotations, 1.0))


class FingerTests(unittest.TestCase):
    def test_a_finger_belongs_to_the_hand_of_its_side(self):
        self.assertEqual('leftHand', bake_vrma.hand_of_finger('leftIndexDistal'))
        self.assertEqual('rightHand', bake_vrma.hand_of_finger('rightThumbMetacarpal'))

    def test_a_bone_that_is_not_a_finger_has_no_hand(self):
        self.assertIsNone(bake_vrma.hand_of_finger('leftHand'))
        self.assertIsNone(bake_vrma.hand_of_finger('rightLowerArm'))


class StallTests(unittest.TestCase):
    def test_a_pose_taken_twice_amid_a_fast_movement_is_a_stall(self):
        angles = [0, 15, 30, 31, 50, 65, 80]
        rotations = [turn_about_z(a) for a in angles]
        self.assertEqual([3], bake_vrma.stalls(rotations))

    def test_slowing_down_to_turn_back_is_not_a_stall(self):
        angles = [0, 15, 26, 32, 34, 33, 28, 18, 4]
        rotations = [turn_about_z(a) for a in angles]
        self.assertEqual([], bake_vrma.stalls(rotations))

    def test_a_stall_goes_halfway_between_its_neighbours(self):
        angles = [0, 15, 30, 31, 50, 65]
        rotations = [turn_about_z(a) for a in angles]
        result = bake_vrma.without_stalls(rotations, [3])
        self.assertAlmostEqual(40.0, angle(result[3], turn_about_z(0)), places=4)
        self.assertEqual(rotations[:3] + rotations[4:], result[:3] + result[4:])



class PathTests(unittest.TestCase):
    def test_only_files_of_the_kind_inside_the_repository_are_used(self):
        inside = os.path.join(bake_vrma.REPOSITORY, 'build', 'motion', 'wave.vrma')
        self.assertEqual(os.path.realpath(inside), bake_vrma.inside_repository(inside, '.vrma'))
        for path, extension in ((os.path.join(bake_vrma.REPOSITORY, '..', 'wave.vrma'), '.vrma'),
                                (os.path.join(bake_vrma.REPOSITORY, 'build', 'wave.json'), '.vrma')):
            with self.assertRaises(SystemExit):
                bake_vrma.inside_repository(path, extension)


if __name__ == '__main__':
    unittest.main()
