using System.Collections.Generic;
using Bomboo.Core;
using NUnit.Framework;
using UnityEngine;

namespace Bomboo.Tests
{
    public class FeedbackTests
    {
        [Test]
        public void Play_outside_play_mode_only_reports_the_event()
        {
            var seen = new List<FeedbackEvent>();
            void Note(FeedbackEvent e, Vector3 at) => seen.Add(e);
            FeedbackService.Played += Note;
            try
            {
                FeedbackService.Play(FeedbackEvent.Penalty);
                FeedbackService.Play(FeedbackEvent.Correct, Vector3.one);
            }
            finally { FeedbackService.Played -= Note; }
            CollectionAssert.AreEqual(new[] { FeedbackEvent.Penalty, FeedbackEvent.Correct }, seen);
            Assert.IsNull(Object.FindAnyObjectByType<FeedbackService>(), "no service object is made in Edit mode");
        }
    }
}
